using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ShareFeatureKit.Editor
{
    /// <summary>Makes a config that already has a 7-day login, quests, chests and achievements to change or delete.</summary>
    internal static class ExampleConfig
    {
        [MenuItem("Assets/Create/Share Feature Kit/Example Config")]
        private static void Create()
        {
            var config = ScriptableObject.CreateInstance<FeatureKitConfig>();
            Fill(config);
            ProjectWindowUtil.CreateAsset(config, "FeatureKitConfig.asset");
        }

        private static void Fill(FeatureKitConfig config)
        {
            var week = new FeatureKitConfig.LoginCalendarEntry { id = "login_7_days" };
            for (var day = 1; day <= 6; day++) week.days.Add(new FeatureKitConfig.LoginDay { rewards = Rewards("coin", 100 * day) });
            week.days.Add(new FeatureKitConfig.LoginDay { rewards = Rewards("gem", 100) });
            config.loginCalendars.Add(week);

            config.timedGifts.Add(new FeatureKitConfig.TimedGiftEntry { id = "free_gift", waitHours = 8, rewards = Rewards("coin", 30) });

            AddQuest(config, "daily_win_3", "daily", "battle_won", 3, ResetPeriod.Daily, "daily_points", 20, Rewards("coin", 50));
            AddQuest(config, "daily_upgrade_1", "daily", "hero_upgraded", 1, ResetPeriod.Daily, "daily_points", 20, Rewards("coin", 50));
            AddQuest(config, "daily_spend_100", "daily", "coin_spent", 100, ResetPeriod.Daily, "daily_points", 20, Rewards("coin", 50));
            for (var points = 20; points <= 60; points += 20)
                AddQuest(config, "daily_chest_" + points, "daily_chests", "daily_points", points, ResetPeriod.Daily, "", 0, Rewards("gem", points / 2));

            AddQuest(config, "weekly_win_20", "weekly", "battle_won", 20, ResetPeriod.Weekly, "", 0, Rewards("gem", 50));
            AddQuest(config, "achievement_win_10", "achievements", "battle_won", 10, ResetPeriod.Never, "", 0, Rewards("gem", 20));
            AddQuest(config, "achievement_win_500", "achievements", "battle_won", 500, ResetPeriod.Never, "", 0, Rewards("gem", 200));
        }

        private static List<Reward> Rewards(string itemId, long amount) => new List<Reward> { new Reward(itemId, amount) };

        private static void AddQuest(FeatureKitConfig config, string id, string group, string signal, long target, ResetPeriod reset,
            string pointsSignal, long points, List<Reward> rewards)
        {
            config.goals.Add(new FeatureKitConfig.GoalEntry
            {
                id = id, group = group, signal = signal, target = target, reset = reset, pointsSignal = pointsSignal, points = points, rewards = rewards
            });
        }
    }
}
