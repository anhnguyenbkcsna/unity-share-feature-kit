using System;
using System.Collections.Generic;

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

    /// <summary>The one object a game talks to. Use it from Unity's main thread only.</summary>
    public sealed class FeatureKit
    {
        private readonly IKitStorage _storage;
        private readonly IKitSerializer _serializer;
        private readonly KitState _state;
        private bool _hasUnsavedChanges;

        public FeatureKit(IEnumerable<GoalDefinition> goals, IKitStorage storage, IKitSerializer serializer, ResetClock clock)
        {
            if (goals == null) throw new ArgumentNullException(nameof(goals));
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));

            _state = LoadState(out var result);
            LoadResult = result;

            Signals = new SignalBus();
            Wallet = new Wallet(_state, SaveNow);
            Inbox = new RewardInbox(_state, Wallet, SaveNow);
            Goals = new GoalTracker(goals, _state, Signals, Clock, Wallet, Inbox, () => _hasUnsavedChanges = true, SaveNow);
            Goals.Refresh();
        }

        public LoadResult LoadResult { get; }
        public ResetClock Clock { get; }
        public SignalBus Signals { get; }
        public Wallet Wallet { get; }
        public RewardInbox Inbox { get; }
        public GoalTracker Goals { get; }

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

            if (state == null || state.balances == null || state.inbox == null || state.goals == null) return null;
            if (state.version > KitState.CurrentVersion)
                throw new InvalidOperationException($"This save is from a newer version of the kit ({state.version}). Update the game to open it.");
            return state;
        }
    }
}
