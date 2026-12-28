using System;
using System.Collections.Generic;
using System.Linq;

namespace ShareFeatureKit
{
    /// <summary>A free gift that comes back some time after each claim, such as every 8 hours.</summary>
    public sealed class TimedGiftDefinition
    {
        public TimedGiftDefinition(string id, TimeSpan wait, IEnumerable<Reward> rewards)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A timed gift needs an id.", nameof(id));
            if (wait <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(wait), $"Timed gift '{id}' needs a wait above zero.");
            Id = id;
            Wait = wait;
            Rewards = (rewards ?? Enumerable.Empty<Reward>()).ToArray();
            if (Rewards.Count == 0) throw new ArgumentException($"Timed gift '{id}' needs a reward.", nameof(rewards));
            foreach (var reward in Rewards) Wallet.Validate(reward.itemId, reward.amount);
        }

        public string Id { get; }
        public TimeSpan Wait { get; }
        public IReadOnlyList<Reward> Rewards { get; }
    }

    /// <summary>Free gifts on a timer. The first one is ready at once.</summary>
    public sealed class TimedGifts
    {
        private readonly List<TimedGiftDefinition> _definitions;
        private readonly Dictionary<string, TimedGiftState> _states = new Dictionary<string, TimedGiftState>();
        private readonly ResetClock _clock;
        private readonly Wallet _wallet;
        private readonly Action _markChanged;
        private readonly Action _save;

        internal TimedGifts(IEnumerable<TimedGiftDefinition> definitions, KitState state, ResetClock clock, Wallet wallet, Action markChanged, Action save)
        {
            _definitions = definitions.ToList();
            _clock = clock;
            _wallet = wallet;
            _markChanged = markChanged;
            _save = save;
            foreach (var definition in _definitions)
            {
                if (_states.ContainsKey(definition.Id)) throw new ArgumentException($"Two timed gifts share the id '{definition.Id}'.");
                var saved = state.gifts.Find(g => g.id == definition.Id);
                if (saved == null)
                {
                    saved = new TimedGiftState { id = definition.Id };
                    state.gifts.Add(saved);
                }
                _states.Add(definition.Id, saved);
            }
        }

        public event Action<TimedGiftDefinition> Changed;

        public IReadOnlyList<TimedGiftDefinition> All => _definitions;

        /// <summary>Time until the gift is ready, for a countdown. Zero when it can be claimed.</summary>
        public TimeSpan TimeLeft(string giftId)
        {
            var definition = Find(giftId);
            var state = _states[giftId];
            if (state.lastClaimTicks == 0) return TimeSpan.Zero;

            var now = _clock.UtcNow.Ticks;
            if (state.lastClaimTicks > now)
            {
                // The clock was moved back. Wait one full round from now, so nobody is locked out for days.
                state.lastClaimTicks = now;
                _markChanged();
            }
            var left = definition.Wait.Ticks - (now - state.lastClaimTicks);
            return left > 0 ? TimeSpan.FromTicks(left) : TimeSpan.Zero;
        }

        public bool CanClaim(string giftId) => TimeLeft(giftId) == TimeSpan.Zero;

        /// <summary>Pays the gift and starts the wait again. Returns false if it isn't ready.</summary>
        public bool TryClaim(string giftId)
        {
            if (!CanClaim(giftId)) return false;
            var definition = Find(giftId);
            _states[giftId].lastClaimTicks = _clock.UtcNow.Ticks;
            _wallet.AddWithoutSaving(definition.Rewards);
            _save();
            _wallet.Announce(definition.Rewards);
            Changed?.Invoke(definition);
            return true;
        }

        private TimedGiftDefinition Find(string giftId) =>
            _definitions.Find(d => d.Id == giftId) ?? throw new ArgumentException($"There is no timed gift with the id '{giftId}'.", nameof(giftId));
    }
}
