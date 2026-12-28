using System;
using System.Collections.Generic;
using System.Linq;

namespace ShareFeatureKit
{
    public enum LoadResult
    {
        NewSave,
        Loaded,

        /// <summary>The latest save was missing or damaged, so the one before it was used.</summary>
        RestoredFromBackup,

        /// <summary>Neither save could be read, so the player starts fresh. The damaged file is kept.</summary>
        Unreadable
    }

    /// <summary>What a game puts in its kit. Leave out what it doesn't use.</summary>
    public sealed class KitDefinitions
    {
        public List<GoalDefinition> Goals { get; } = new List<GoalDefinition>();
        public List<LoginCalendarDefinition> LoginCalendars { get; } = new List<LoginCalendarDefinition>();
        public List<TimedGiftDefinition> TimedGifts { get; } = new List<TimedGiftDefinition>();
    }

    /// <summary>The one object a game talks to. Use it from Unity's main thread only.</summary>
    public sealed class FeatureKit
    {
        private readonly IKitStorage _storage;
        private readonly IKitSerializer _serializer;
        private readonly KitState _state;
        private bool _hasUnsavedChanges;

        public FeatureKit(KitDefinitions definitions, IKitStorage storage, IKitSerializer serializer, ResetClock clock)
        {
            if (definitions == null) throw new ArgumentNullException(nameof(definitions));
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));

            _state = LoadState(out var result);
            LoadResult = result;

            Signals = new SignalBus();
            Wallet = new Wallet(_state, SaveNow);
            Inbox = new RewardInbox(_state, Wallet, SaveNow);
            Goals = new GoalTracker(definitions.Goals, _state, Signals, Clock, Wallet, Inbox, () => _hasUnsavedChanges = true, SaveNow);
            LoginCalendars = new LoginCalendars(definitions.LoginCalendars, _state, Clock, Wallet, SaveNow);
            TimedGifts = new TimedGifts(definitions.TimedGifts, _state, Clock, Wallet, () => _hasUnsavedChanges = true, SaveNow);
            Goals.Refresh();

            RedDots = new RedDots();
            foreach (var group in definitions.Goals.Select(g => g.Group).Distinct().ToArray())
                RedDots.Add(group.Length == 0 ? "goals" : "goals/" + group, () => Goals.InGroup(group).Count(g => Goals.Status(g.Id) == GoalStatus.ReadyToClaim));
            foreach (var calendar in LoginCalendars.All)
                RedDots.Add("login/" + calendar.Id, () => LoginCalendars.CanClaim(calendar.Id) ? 1 : 0);
            foreach (var gift in TimedGifts.All)
                RedDots.Add("gifts/" + gift.Id, () => TimedGifts.CanClaim(gift.Id) ? 1 : 0);
            RedDots.Add("inbox", () => Inbox.Messages.Count);
            Goals.Changed += _ => RedDots.Refresh();
            LoginCalendars.Changed += _ => RedDots.Refresh();
            TimedGifts.Changed += _ => RedDots.Refresh();
            Inbox.Changed += RedDots.Refresh;
        }

        public LoadResult LoadResult { get; }
        public ResetClock Clock { get; }
        public SignalBus Signals { get; }
        public Wallet Wallet { get; }
        public RewardInbox Inbox { get; }
        public GoalTracker Goals { get; }
        public LoginCalendars LoginCalendars { get; }
        public TimedGifts TimedGifts { get; }

        /// <summary>Paths: goals/(group), login/(calendar id), gifts/(gift id) and inbox, plus any that the game adds.</summary>
        public RedDots RedDots { get; }

        /// <summary>Starts a new day where one is due and updates the red dots. FeatureKitRunner calls it once a second.</summary>
        public void Refresh()
        {
            Goals.Refresh();
            RedDots.Refresh();
        }

        /// <summary>
        /// Saves progress that isn't saved yet. Call it when the game pauses or quits.
        /// Claims, spending and resets save themselves at once.
        /// </summary>
        public void Save()
        {
            if (_hasUnsavedChanges) SaveNow();
        }

        private void SaveNow()
        {
            _hasUnsavedChanges = true;
            _storage.Save(_serializer.Serialize(_state));
            _hasUnsavedChanges = false;
        }

        private KitState LoadState(out LoadResult result)
        {
            var latest = _storage.Load();
            var state = Parse(latest);
            if (state != null)
            {
                result = LoadResult.Loaded;
                return state;
            }

            if (latest != null) _storage.SetAsideDamagedSave();

            var backup = _storage.LoadBackup();
            state = Parse(backup);
            if (state != null)
            {
                result = LoadResult.RestoredFromBackup;
                return state;
            }

            result = latest == null && backup == null ? LoadResult.NewSave : LoadResult.Unreadable;
            return new KitState();
        }

        private KitState Parse(string data)
        {
            if (string.IsNullOrWhiteSpace(data)) return null;

            KitState state;
            try
            {
                state = _serializer.Deserialize(data);
            }
            catch (Exception)
            {
                return null;
            }

            // Older saves don't have the features that came later.
            if (state != null)
            {
                state.calendars ??= new List<LoginCalendarState>();
                state.gifts ??= new List<TimedGiftState>();
            }
            if (state == null || state.balances == null || state.inbox == null || state.goals == null) return null;
            if (state.version > KitState.CurrentVersion)
                throw new InvalidOperationException($"This save is from a newer version of the kit ({state.version}). Update the game to open it.");
            return state;
        }
    }
}
