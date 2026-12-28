using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShareFeatureKit
{
    /// <summary>A game's settings. Create one with Assets > Create > Share Feature Kit > Config.</summary>
    [CreateAssetMenu(menuName = "Share Feature Kit/Config", fileName = "FeatureKitConfig")]
    public sealed class FeatureKitConfig : ScriptableObject
    {
        [Serializable]
        public sealed class GoalEntry
        {
            [Tooltip("Never change this after release: saves use it to find the player's progress.")]
            public string id;
            [Tooltip("Free text to list goals together, such as daily, weekly or achievement.")]
            public string group;
            [Tooltip("What the game reports, such as battle_won.")]
            public string signal;
            public long target = 1;
            public ResetPeriod reset;
            public List<Reward> rewards = new List<Reward>();
            [Tooltip("Optional. Sent when the player claims this goal, such as daily_points. A quest chest is a goal that listens to it.")]
            public string pointsSignal;
            public long points;
        }

        [Serializable]
        public sealed class LoginDay
        {
            public List<Reward> rewards = new List<Reward>();
        }

        [Serializable]
        public sealed class LoginCalendarEntry
        {
            [Tooltip("Never change this after release: saves use it to find the player's progress.")]
            public string id;
            [Tooltip("Start again at day 1 after the last day.")]
            public bool repeats = true;
            [Tooltip("Send the player back to day 1 when they miss a day.")]
            public bool restartsWhenMissed;
            public List<LoginDay> days = new List<LoginDay>();
        }

        [Serializable]
        public sealed class TimedGiftEntry
        {
            [Tooltip("Never change this after release: saves use it to find the player's progress.")]
            public string id;
            [Tooltip("Hours to wait after each claim. 0.5 is 30 minutes.")]
            public float waitHours = 8;
            public List<Reward> rewards = new List<Reward>();
        }

        [Tooltip("Hour of the daily and weekly reset, in UTC.")]
        [Range(0, 23)] public int resetHourUtc;
        public DayOfWeek weekStart = DayOfWeek.Monday;
        public List<GoalEntry> goals = new List<GoalEntry>();
        public List<LoginCalendarEntry> loginCalendars = new List<LoginCalendarEntry>();
        public List<TimedGiftEntry> timedGifts = new List<TimedGiftEntry>();

        public FeatureKit CreateKit(IKitStorage storage, IClock clock = null)
        {
            var definitions = new KitDefinitions();
            foreach (var entry in goals)
                definitions.Goals.Add(new GoalDefinition(entry.id, entry.signal, entry.target, entry.reset, entry.rewards, entry.group, entry.pointsSignal, entry.points));
            foreach (var entry in loginCalendars)
                definitions.LoginCalendars.Add(new LoginCalendarDefinition(entry.id, entry.days.Select(d => d.rewards), entry.repeats, entry.restartsWhenMissed));
            foreach (var entry in timedGifts)
                definitions.TimedGifts.Add(new TimedGiftDefinition(entry.id, TimeSpan.FromHours(entry.waitHours), entry.rewards));

            var resetClock = new ResetClock(clock ?? new SystemClock(), TimeSpan.FromHours(resetHourUtc), weekStart);
            return new FeatureKit(definitions, storage, new JsonUtilitySerializer(), resetClock);
        }
    }
}
