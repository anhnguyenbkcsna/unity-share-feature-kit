using System;
using System.Collections.Generic;
using System.Linq;

namespace ShareFeatureKit
{
    public enum LoginDayStatus
    {
        Locked,
        ReadyToClaim,
        Claimed
    }

    /// <summary>One reward a day. Give it 7 days for a 7-day login, or 28 for a monthly calendar.</summary>
    public sealed class LoginCalendarDefinition
    {
        /// <param name="days">The rewards of day 1, day 2 and so on.</param>
        /// <param name="repeats">Start again at day 1 after the last day. If false, the calendar is over then.</param>
        /// <param name="restartsWhenMissed">Send the player back to day 1 after a missed day. If false, they carry on where they were.</param>
        public LoginCalendarDefinition(string id, IEnumerable<IEnumerable<Reward>> days, bool repeats = true, bool restartsWhenMissed = false)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A login calendar needs an id.", nameof(id));
            Id = id;
            Days = (days ?? throw new ArgumentNullException(nameof(days))).Select(d => (IReadOnlyList<Reward>)d.ToArray()).ToArray();
            if (Days.Count == 0) throw new ArgumentException($"Login calendar '{id}' needs at least one day.", nameof(days));
            foreach (var reward in Days.SelectMany(d => d)) Wallet.Validate(reward.itemId, reward.amount);
            Repeats = repeats;
            RestartsWhenMissed = restartsWhenMissed;
        }

        public string Id { get; }
        public IReadOnlyList<IReadOnlyList<Reward>> Days { get; }
        public bool Repeats { get; }
        public bool RestartsWhenMissed { get; }
    }

    /// <summary>7-day login and other calendars that give one reward a day.</summary>
    public sealed class LoginCalendars
    {
        private readonly List<LoginCalendarDefinition> _definitions;
        private readonly Dictionary<string, LoginCalendarState> _states = new Dictionary<string, LoginCalendarState>();
        private readonly ResetClock _clock;
        private readonly Wallet _wallet;
        private readonly Action _save;

        internal LoginCalendars(IEnumerable<LoginCalendarDefinition> definitions, KitState state, ResetClock clock, Wallet wallet, Action save)
        {
            _definitions = definitions.ToList();
            _clock = clock;
            _wallet = wallet;
            _save = save;
            foreach (var definition in _definitions)
            {
                if (_states.ContainsKey(definition.Id)) throw new ArgumentException($"Two login calendars share the id '{definition.Id}'.");
                var saved = state.calendars.Find(c => c.id == definition.Id);
                if (saved == null)
                {
                    saved = new LoginCalendarState { id = definition.Id };
                    state.calendars.Add(saved);
                }
                _states.Add(definition.Id, saved);
            }
        }

        public event Action<LoginCalendarDefinition> Changed;

        public IReadOnlyList<LoginCalendarDefinition> All => _definitions;

        public bool CanClaim(string calendarId)
        {
            var definition = Find(calendarId);
            var state = _states[calendarId];
            // "Greater than" on purpose: a clock moved back must not give the same day twice.
            return _clock.CurrentPeriod(ResetPeriod.Daily) > state.lastClaimDay
                && (definition.Repeats || ClaimedDays(definition, state) < definition.Days.Count);
        }

        /// <param name="day">1 for the first day.</param>
        public LoginDayStatus DayStatus(string calendarId, int day)
        {
            var definition = Find(calendarId);
            if (day < 1 || day > definition.Days.Count) throw new ArgumentOutOfRangeException(nameof(day));
            var claimed = ClaimedDays(definition, _states[calendarId]);
            if (day <= claimed) return LoginDayStatus.Claimed;
            return day == claimed + 1 && CanClaim(calendarId) ? LoginDayStatus.ReadyToClaim : LoginDayStatus.Locked;
        }

        /// <summary>Pays today's reward. Returns the day that was claimed, or 0 if there is nothing to claim now.</summary>
        public int TryClaim(string calendarId)
        {
            if (!CanClaim(calendarId)) return 0;
            var definition = Find(calendarId);
            var state = _states[calendarId];
            var day = ClaimedDays(definition, state) + 1;
            var rewards = definition.Days[day - 1];

            state.claimedDays = day;
            state.lastClaimDay = _clock.CurrentPeriod(ResetPeriod.Daily);
            _wallet.AddWithoutSaving(rewards);
            _save();
            _wallet.Announce(rewards);
            Changed?.Invoke(definition);
            return day;
        }

        /// <summary>How many days of the current round are claimed, once a new round or a missed day is counted.</summary>
        private int ClaimedDays(LoginCalendarDefinition definition, LoginCalendarState state)
        {
            var today = _clock.CurrentPeriod(ResetPeriod.Daily);
            var roundIsOver = state.claimedDays >= definition.Days.Count;
            // A finished round stays on screen as claimed until the next day begins.
            if (roundIsOver) return definition.Repeats && today > state.lastClaimDay ? 0 : definition.Days.Count;
            return definition.RestartsWhenMissed && today > state.lastClaimDay + 1 ? 0 : state.claimedDays;
        }

        private LoginCalendarDefinition Find(string calendarId) =>
            _definitions.Find(d => d.Id == calendarId) ?? throw new ArgumentException($"There is no login calendar with the id '{calendarId}'.", nameof(calendarId));
    }
}
