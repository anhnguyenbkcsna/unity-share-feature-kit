using System;
using System.Collections.Generic;
using System.Linq;

namespace ShareFeatureKit
{
    public enum GoalStatus
    {
        InProgress,
        ReadyToClaim,
        Claimed
    }

    /// <summary>
    /// One thing to count to. A daily quest, a weekly quest and an achievement are the same goal
    /// with a different <see cref="Reset"/>.
    /// </summary>
    public sealed class GoalDefinition
    {
        /// <param name="pointsSignal">Sent when the player claims this goal. A quest chest is a goal that listens to it.</param>
        /// <param name="points">How many points that signal carries.</param>
        public GoalDefinition(string id, string signal, long target, ResetPeriod reset, IEnumerable<Reward> rewards, string group = "",
            string pointsSignal = "", long points = 0)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A goal needs an id.", nameof(id));
            if (string.IsNullOrEmpty(signal)) throw new ArgumentException($"Goal '{id}' needs a signal.", nameof(signal));
            if (target <= 0) throw new ArgumentOutOfRangeException(nameof(target), $"Goal '{id}' needs a target above zero.");
            if (!Enum.IsDefined(typeof(ResetPeriod), reset)) throw new ArgumentOutOfRangeException(nameof(reset));
            Id = id;
            Signal = signal;
            Target = target;
            Reset = reset;
            Group = group ?? "";
            PointsSignal = pointsSignal ?? "";
            Points = points;
            if (points < 0 || points > 0 != PointsSignal.Length > 0)
                throw new ArgumentException($"Goal '{id}' needs both a points signal and points above zero, or neither.");
            Rewards = (rewards ?? Enumerable.Empty<Reward>()).ToArray();
            foreach (var reward in Rewards) Wallet.Validate(reward.itemId, reward.amount);
        }

        public string Id { get; }
        public string Signal { get; }
        public long Target { get; }
        public ResetPeriod Reset { get; }
        public string Group { get; }
        public IReadOnlyList<Reward> Rewards { get; }
        public string PointsSignal { get; }
        public long Points { get; }
    }

    /// <summary>Counts signals towards goals, resets them on time and pays each reward once.</summary>
    public sealed class GoalTracker
    {
        private readonly List<GoalDefinition> _definitions;
        private readonly Dictionary<string, GoalDefinition> _byId = new Dictionary<string, GoalDefinition>();
        private readonly Dictionary<string, GoalState> _states = new Dictionary<string, GoalState>();
        private readonly ResetClock _clock;
        private readonly Wallet _wallet;
        private readonly RewardInbox _inbox;
        private readonly Action _markChanged;
        private readonly Action _save;

        internal GoalTracker(IEnumerable<GoalDefinition> definitions, KitState state, SignalBus signals, ResetClock clock,
            Wallet wallet, RewardInbox inbox, Action markChanged, Action save)
        {
            _definitions = definitions.ToList();
            _clock = clock;
            _wallet = wallet;
            _inbox = inbox;
            _markChanged = markChanged;
            _save = save;

            foreach (var definition in _definitions)
            {
                if (_byId.ContainsKey(definition.Id)) throw new ArgumentException($"Two goals share the id '{definition.Id}'.");
                _byId.Add(definition.Id, definition);

                var saved = state.goals.Find(g => g.id == definition.Id);
                if (saved == null)
                {
                    saved = new GoalState { id = definition.Id, reset = definition.Reset, period = clock.CurrentPeriod(definition.Reset) };
                    state.goals.Add(saved);
                }
                else if (saved.reset != definition.Reset)
                {
                    // The game changed this goal's reset in an update. Day and week numbers don't compare, so start counting from now.
                    saved.reset = definition.Reset;
                    saved.period = clock.CurrentPeriod(definition.Reset);
                }
                _states.Add(definition.Id, saved);
            }

            signals.Published += OnSignal;
        }

        /// <summary>Raised when a goal's progress or status changes.</summary>
        public event Action<GoalDefinition> Changed;

        public IReadOnlyList<GoalDefinition> All => _definitions;

        public IEnumerable<GoalDefinition> InGroup(string group) => _definitions.Where(d => d.Group == group);

        public long Progress(string goalId)
        {
            Refresh();
            return Math.Min(State(goalId).progress, _byId[goalId].Target);
        }

        public GoalStatus Status(string goalId)
        {
            Refresh();
            return StatusOf(_byId[RequireId(goalId)]);
        }

        /// <summary>Pays the rewards into the wallet. Returns false if the goal isn't finished or was already claimed.</summary>
        public bool TryClaim(string goalId)
        {
            Refresh();
            var definition = _byId[RequireId(goalId)];
            if (StatusOf(definition) != GoalStatus.ReadyToClaim) return false;

            _states[goalId].claimed = true;
            _wallet.AddWithoutSaving(definition.Rewards);
            // Points are counted before the save, so a crash can't keep the reward and lose the points.
            var moved = definition.Points > 0 ? Count(definition.PointsSignal, definition.Points) : null;
            _save();
            _wallet.Announce(definition.Rewards);
            Changed?.Invoke(definition);
            if (moved != null)
                foreach (var goal in moved) Changed?.Invoke(goal);
            return true;
        }

        /// <summary>
        /// Starts a new day or week where one is due. Finished rewards that nobody claimed go to the inbox.
        /// It runs before every read and claim, so calling it yourself is only needed to update an open screen.
        /// </summary>
        public void Refresh()
        {
            List<GoalDefinition> restarted = null;
            var sentToInbox = false;

            foreach (var definition in _definitions)
            {
                var state = _states[definition.Id];
                var now = _clock.CurrentPeriod(definition.Reset);
                // "Less than" on purpose: a clock moved back must not restart a goal that was already claimed.
                if (now <= state.period) continue;

                if (StatusOf(definition) == GoalStatus.ReadyToClaim && definition.Rewards.Count > 0)
                {
                    _inbox.SendWithoutSaving(definition.Id, definition.Rewards);
                    sentToInbox = true;
                }
                state.progress = 0;
                state.claimed = false;
                state.period = now;
                (restarted ??= new List<GoalDefinition>()).Add(definition);
            }

            if (restarted == null) return;
            _save();
            if (sentToInbox) _inbox.Announce();
            foreach (var definition in restarted) Changed?.Invoke(definition);
        }

        private void OnSignal(string signal, long amount)
        {
            Refresh();
            var moved = Count(signal, amount);
            if (moved.Count == 0) return;
            _markChanged();
            foreach (var definition in moved) Changed?.Invoke(definition);
        }

        private List<GoalDefinition> Count(string signal, long amount)
        {
            var moved = new List<GoalDefinition>();
            foreach (var definition in _definitions)
            {
                if (definition.Signal != signal) continue;
                var state = _states[definition.Id];
                if (state.claimed || state.progress >= definition.Target) continue;
                state.progress = amount >= definition.Target - state.progress ? definition.Target : state.progress + amount;
                moved.Add(definition);
            }
            return moved;
        }

        private GoalStatus StatusOf(GoalDefinition definition)
        {
            var state = _states[definition.Id];
            if (state.claimed) return GoalStatus.Claimed;
            return state.progress >= definition.Target ? GoalStatus.ReadyToClaim : GoalStatus.InProgress;
        }

        private GoalState State(string goalId) => _states[RequireId(goalId)];

        private string RequireId(string goalId)
        {
            if (goalId == null || !_byId.ContainsKey(goalId)) throw new ArgumentException($"There is no goal with the id '{goalId}'.", nameof(goalId));
            return goalId;
        }
    }
}
