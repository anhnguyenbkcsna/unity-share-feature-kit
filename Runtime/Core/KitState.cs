using System;
using System.Collections.Generic;

namespace ShareFeatureKit
{
    // Plain public fields and lists, because Unity's JsonUtility can't save dictionaries or properties.

    [Serializable]
    public sealed class KitState
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public List<Reward> balances = new List<Reward>();
        public List<InboxMessage> inbox = new List<InboxMessage>();
        public long nextInboxId = 1;
        public List<GoalState> goals = new List<GoalState>();
        public List<LoginCalendarState> calendars = new List<LoginCalendarState>();
        public List<TimedGiftState> gifts = new List<TimedGiftState>();
    }

    [Serializable]
    public sealed class TimedGiftState
    {
        public string id;
        public long lastClaimTicks;
    }

    [Serializable]
    public sealed class LoginCalendarState
    {
        public string id;
        public int claimedDays;
        public long lastClaimDay;
    }

    [Serializable]
    public sealed class GoalState
    {
        public string id;
        public long progress;
        public bool claimed;
        public ResetPeriod reset;
        public long period;
    }

    [Serializable]
    public sealed class InboxMessage
    {
        public long id;
        public string source;
        public List<Reward> rewards = new List<Reward>();
    }

    [Serializable]
    public struct Reward
    {
        public string itemId;
        public long amount;

        public Reward(string itemId, long amount)
        {
            this.itemId = itemId;
            this.amount = amount;
        }
    }
}
