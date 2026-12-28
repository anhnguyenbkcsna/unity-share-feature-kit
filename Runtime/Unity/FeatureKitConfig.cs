using System;
using System.Collections.Generic;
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
        }

        [Tooltip("Hour of the daily and weekly reset, in UTC.")]
        [Range(0, 23)] public int resetHourUtc;
        public DayOfWeek weekStart = DayOfWeek.Monday;
        public List<GoalEntry> goals = new List<GoalEntry>();

        public FeatureKit CreateKit(IKitStorage storage, IClock clock = null)
        {
            var definitions = new List<GoalDefinition>();
            foreach (var entry in goals)
                definitions.Add(new GoalDefinition(entry.id, entry.signal, entry.target, entry.reset, entry.rewards, entry.group));

            var resetClock = new ResetClock(clock ?? new SystemClock(), TimeSpan.FromHours(resetHourUtc), weekStart);
            return new FeatureKit(definitions, storage, new JsonUtilitySerializer(), resetClock);
        }
    }
}
