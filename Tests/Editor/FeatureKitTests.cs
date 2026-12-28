using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace ShareFeatureKit.Tests
{
    public sealed class FeatureKitTests
    {
        private sealed class FakeClock : IClock
        {
            public DateTime UtcNow { get; set; } = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc); // a Monday
        }

        /// <summary>Keeps a copy of each saved state. "damaged" stands for text that can't be read.</summary>
        private sealed class CopySerializer : IKitSerializer
        {
            private readonly System.Collections.Generic.Dictionary<string, KitState> _saved = new System.Collections.Generic.Dictionary<string, KitState>();

            public string Serialize(KitState s)
            {
                var key = "save " + _saved.Count;
                _saved[key] = Copy(s);
                return key;
            }

            public KitState Deserialize(string data) => _saved.TryGetValue(data, out var s) ? Copy(s) : throw new FormatException();

            private static KitState Copy(KitState s) => new KitState
            {
                version = s.version,
                nextInboxId = s.nextInboxId,
                balances = s.balances.ToList(),
                inbox = s.inbox.Select(m => new InboxMessage { id = m.id, source = m.source, rewards = m.rewards.ToList() }).ToList(),
                goals = s.goals.Select(g => new GoalState { id = g.id, progress = g.progress, claimed = g.claimed, reset = g.reset, period = g.period }).ToList(),
                calendars = s.calendars?.Select(c => new LoginCalendarState { id = c.id, claimedDays = c.claimedDays, lastClaimDay = c.lastClaimDay }).ToList(),
                gifts = s.gifts?.Select(g => new TimedGiftState { id = g.id, lastClaimTicks = g.lastClaimTicks }).ToList()
            };
        }

        private FakeClock _clock;
        private CopySerializer _serializer;
        private string _folder;
        private string _file;
        private LoginCalendarDefinition[] _calendars;
        private TimedGiftDefinition[] _gifts;

        [SetUp]
        public void SetUp()
        {
            _clock = new FakeClock();
            _calendars = new LoginCalendarDefinition[0];
            _gifts = new TimedGiftDefinition[0];
            _serializer = new CopySerializer();
            _folder = Path.Combine(Path.GetTempPath(), "feature-kit-" + Guid.NewGuid().ToString("N"));
            _file = Path.Combine(_folder, "save.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private static GoalDefinition Goal(string id, long target, ResetPeriod reset, long coins = 50) =>
            new GoalDefinition(id, "battle_won", target, reset, new[] { new Reward("coin", coins) }, reset.ToString());

        private FeatureKit Open(params GoalDefinition[] goals)
        {
            if (goals.Length == 0)
                goals = new[] { Goal("daily", 3, ResetPeriod.Daily), Goal("weekly", 5, ResetPeriod.Weekly, 200), Goal("achievement", 7, ResetPeriod.Never, 1000) };
            var definitions = new KitDefinitions();
            definitions.Goals.AddRange(goals);
            definitions.LoginCalendars.AddRange(_calendars);
            definitions.TimedGifts.AddRange(_gifts);
            return new FeatureKit(definitions, new FileStorage(_file), _serializer, new ResetClock(_clock));
        }

        [Test]
        public void OneSignalMovesEveryGoalThatListens()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 2);
            kit.Signals.Publish("something_else");
            Assert.AreEqual(2, kit.Goals.Progress("daily"));
            Assert.AreEqual(2, kit.Goals.Progress("weekly"));
            Assert.AreEqual(2, kit.Goals.Progress("achievement"));
        }

        [Test]
        public void ProgressStopsAtTheTargetEvenForHugeAmounts()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won");
            kit.Signals.Publish("battle_won", long.MaxValue);
            Assert.AreEqual(3, kit.Goals.Progress("daily"));
            Assert.AreEqual(GoalStatus.ReadyToClaim, kit.Goals.Status("daily"));
        }

        [Test]
        public void RewardIsPaidOnlyOnce()
        {
            var kit = Open();
            Assert.IsFalse(kit.Goals.TryClaim("daily"));
            kit.Signals.Publish("battle_won", 3);
            Assert.IsTrue(kit.Goals.TryClaim("daily"));
            Assert.IsFalse(kit.Goals.TryClaim("daily"));
            Assert.AreEqual(50, kit.Wallet.Get("coin"));
        }

        [Test]
        public void ClaimingAgainInsideTheWalletEventPaysNothing()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 3);
            kit.Wallet.Changed += (item, amount) => Assert.IsFalse(kit.Goals.TryClaim("daily"));
            Assert.IsTrue(kit.Goals.TryClaim("daily"));
            Assert.AreEqual(50, kit.Wallet.Get("coin"));
        }

        [Test]
        public void RewardCannotBeClaimedAgainAfterARestart()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 3);
            kit.Goals.TryClaim("daily");

            kit = Open(); // no Save() call: a claim saves itself
            Assert.AreEqual(LoadResult.Loaded, kit.LoadResult);
            Assert.AreEqual(GoalStatus.Claimed, kit.Goals.Status("daily"));
            Assert.IsFalse(kit.Goals.TryClaim("daily"));
            Assert.AreEqual(50, kit.Wallet.Get("coin"));
        }

        [Test]
        public void DailyResetsAtMidnightAndTheOthersDoNot()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 2);
            _clock.UtcNow = new DateTime(2026, 12, 28, 23, 59, 59, DateTimeKind.Utc);
            Assert.AreEqual(2, kit.Goals.Progress("daily"));
            _clock.UtcNow = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc);
            Assert.AreEqual(0, kit.Goals.Progress("daily"));
            Assert.AreEqual(2, kit.Goals.Progress("weekly"));
            Assert.AreEqual(2, kit.Goals.Progress("achievement"));
        }

        [Test]
        public void WeeklyResetsOnMonday()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 2);
            _clock.UtcNow = new DateTime(2027, 1, 3, 23, 59, 59, DateTimeKind.Utc);
            Assert.AreEqual(2, kit.Goals.Progress("weekly"));
            _clock.UtcNow = new DateTime(2027, 1, 4, 0, 0, 0, DateTimeKind.Utc);
            Assert.AreEqual(0, kit.Goals.Progress("weekly"));
        }

        [Test]
        public void FinishedButUnclaimedRewardGoesToTheInboxOnce()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 3);
            kit.Save();
            _clock.UtcNow = _clock.UtcNow.AddDays(3);

            kit = Open();
            kit = Open();
            Assert.AreEqual(1, kit.Inbox.Messages.Count);
            var message = kit.Inbox.Messages[0];
            Assert.AreEqual("daily", message.source);
            Assert.IsTrue(kit.Inbox.TryClaim(message.id));
            Assert.IsFalse(kit.Inbox.TryClaim(message.id));
            Assert.AreEqual(50, kit.Wallet.Get("coin"));
        }

        [Test]
        public void MovingTheClockBackDoesNotRestartAClaimedGoal()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 3);
            kit.Goals.TryClaim("daily");
            _clock.UtcNow = _clock.UtcNow.AddDays(-1);
            Assert.AreEqual(GoalStatus.Claimed, kit.Goals.Status("daily"));
            _clock.UtcNow = _clock.UtcNow.AddDays(1);
            Assert.AreEqual(GoalStatus.Claimed, kit.Goals.Status("daily"));
        }

        [TestCase(DayOfWeek.Monday)]
        [TestCase(DayOfWeek.Wednesday)]
        [TestCase(DayOfWeek.Sunday)]
        public void PeriodsChangeExactlyAtTheResetMoment(DayOfWeek weekStart)
        {
            var resetAt = TimeSpan.FromHours(5);
            var clock = new ResetClock(_clock, resetAt, weekStart);
            for (var hour = 0; hour < 24 * 15; hour++)
            {
                _clock.UtcNow = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc).AddHours(hour);
                foreach (var period in new[] { ResetPeriod.Daily, ResetPeriod.Weekly })
                {
                    var start = _clock.UtcNow;
                    var before = clock.CurrentPeriod(period);
                    var left = clock.TimeUntilReset(period).Value;
                    Assert.Greater(left, TimeSpan.Zero);

                    _clock.UtcNow = start + left - TimeSpan.FromTicks(1);
                    Assert.AreEqual(before, clock.CurrentPeriod(period));
                    _clock.UtcNow = start + left;
                    Assert.AreEqual(before + 1, clock.CurrentPeriod(period));
                    Assert.AreEqual(resetAt, _clock.UtcNow.TimeOfDay);
                    if (period == ResetPeriod.Weekly) Assert.AreEqual(weekStart, _clock.UtcNow.DayOfWeek);
                    _clock.UtcNow = start;
                }
            }
            Assert.IsNull(clock.TimeUntilReset(ResetPeriod.Never));
        }

        [Test]
        public void WalletNeverGoesBelowZeroOrWrapsRound()
        {
            var kit = Open();
            kit.Wallet.Add("gem", 10);
            Assert.IsFalse(kit.Wallet.TrySpend("gem", 11));
            Assert.IsTrue(kit.Wallet.TrySpend("gem", 4));
            Assert.AreEqual(6, kit.Wallet.Get("gem"));
            kit.Wallet.Add("gem", long.MaxValue);
            Assert.AreEqual(long.MaxValue, kit.Wallet.Get("gem"));
            Assert.Throws<ArgumentOutOfRangeException>(() => kit.Wallet.Add("gem", -1));
        }

        [Test]
        public void DamagedSaveFallsBackToTheBackupAndIsKept()
        {
            var kit = Open();
            kit.Wallet.Add("coin", 5);
            kit.Wallet.Add("coin", 5);
            File.WriteAllText(_file, "damaged");

            kit = Open();
            Assert.AreEqual(LoadResult.RestoredFromBackup, kit.LoadResult);
            Assert.AreEqual(5, kit.Wallet.Get("coin"));
            Assert.AreEqual("damaged", File.ReadAllText(_file + ".damaged"));
        }

        [Test]
        public void CrashBetweenTheTwoFileMovesLosesOnlyTheLastSave()
        {
            var kit = Open();
            kit.Wallet.Add("coin", 5);
            File.Move(_file, _file + ".bak");

            kit = Open();
            Assert.AreEqual(LoadResult.RestoredFromBackup, kit.LoadResult);
            Assert.AreEqual(5, kit.Wallet.Get("coin"));
        }

        [Test]
        public void AddingRemovingAndChangingGoalsKeepsTheRestOfTheSave()
        {
            var kit = Open();
            kit.Signals.Publish("battle_won", 2);
            kit.Save();

            kit = Open(Goal("daily", 3, ResetPeriod.Weekly), Goal("new", 4, ResetPeriod.Daily));
            Assert.AreEqual(2, kit.Goals.Progress("daily"));
            Assert.AreEqual(0, kit.Goals.Progress("new"));
            kit.Signals.Publish("battle_won");
            kit.Save();

            kit = Open();
            Assert.AreEqual(2, kit.Goals.Progress("achievement"));
        }

        [Test]
        public void ClaimedQuestsFillTheChestsAndBothResetTogether()
        {
            GoalDefinition Quest(string id, string signal) =>
                new GoalDefinition(id, signal, 1, ResetPeriod.Daily, new[] { new Reward("coin", 10) }, "daily", "daily_points", 20);
            GoalDefinition Chest(int points) =>
                new GoalDefinition("chest_" + points, "daily_points", points, ResetPeriod.Daily, new[] { new Reward("gem", points) }, "daily_chests");
            var goals = new[] { Quest("win", "battle_won"), Quest("upgrade", "hero_upgraded"), Chest(20), Chest(40), Chest(60) };

            var kit = Open(goals);
            kit.Signals.Publish("battle_won");
            Assert.AreEqual(0, kit.Goals.Progress("chest_20"), "points come from claiming, not from finishing");
            Assert.IsTrue(kit.Goals.TryClaim("win"));

            kit = Open(goals); // no Save() call: the points are saved with the claim
            Assert.AreEqual(20, kit.Goals.Progress("chest_40"));
            Assert.IsTrue(kit.Goals.TryClaim("chest_20"));
            Assert.IsFalse(kit.Goals.TryClaim("chest_40"));
            kit.Signals.Publish("hero_upgraded");
            kit.Goals.TryClaim("upgrade");
            Assert.AreEqual(GoalStatus.ReadyToClaim, kit.Goals.Status("chest_40"));

            _clock.UtcNow = _clock.UtcNow.AddDays(1);
            Assert.AreEqual(0, kit.Goals.Progress("chest_60"));
            Assert.AreEqual("chest_40", kit.Inbox.Messages.Single().source);
            Assert.AreEqual(20, kit.Wallet.Get("gem"));
        }

        [Test]
        public void PointsNeedASignalAndTheOtherWayRound()
        {
            Assert.Throws<ArgumentException>(() => new GoalDefinition("a", "s", 1, ResetPeriod.Daily, null, points: 5));
            Assert.Throws<ArgumentException>(() => new GoalDefinition("a", "s", 1, ResetPeriod.Daily, null, pointsSignal: "p"));
        }

        [Test]
        public void RedDotsFollowEverythingThatCanBeClaimed()
        {
            _calendars = new[] { Week() };
            var kit = Open();
            var changes = 0;
            kit.RedDots.Changed += () => changes++;
            Assert.AreEqual(1, kit.RedDots.Count());
            Assert.IsTrue(kit.RedDots.IsOn("login"));

            kit.LoginCalendars.TryClaim("week");
            Assert.IsFalse(kit.RedDots.IsOn());
            Assert.AreEqual(1, changes);

            kit.Signals.Publish("battle_won", 5);
            Assert.AreEqual(1, kit.RedDots.Count("goals/Daily"));
            Assert.AreEqual(2, kit.RedDots.Count("goals"));
            Assert.AreEqual(0, kit.RedDots.Count("goal"), "only whole path parts match");

            _clock.UtcNow = _clock.UtcNow.AddDays(1);
            kit.Refresh();
            Assert.AreEqual(1, kit.RedDots.Count("goals"), "the weekly quest still waits");
            Assert.AreEqual(1, kit.RedDots.Count("inbox"), "the daily reward moved to the inbox");
            Assert.AreEqual(1, kit.RedDots.Count("login"), "a new login day");

            var before = changes;
            kit.Refresh();
            Assert.AreEqual(before, changes, "no change, no event");
        }

        [Test]
        public void AGameCanAddItsOwnRedDot()
        {
            var kit = Open();
            var gifts = 0;
            kit.RedDots.Add("shop/free_gift", () => gifts);
            Assert.IsFalse(kit.RedDots.IsOn("shop"));
            gifts = 2;
            kit.RedDots.Refresh();
            Assert.AreEqual(2, kit.RedDots.Count("shop"));
            Assert.Throws<ArgumentException>(() => kit.RedDots.Add("shop/free_gift", () => 0));
        }

        private static LoginCalendarDefinition Week(bool repeats = true, bool restarts = false) =>
            new LoginCalendarDefinition("week", Enumerable.Range(1, 7).Select(day => new[] { new Reward("gem", day) }), repeats, restarts);

        [Test]
        public void LoginGivesOneRewardADayForSevenDaysAndThenStartsAgain()
        {
            _calendars = new[] { Week() };
            var kit = Open();
            for (var day = 1; day <= 7; day++)
            {
                Assert.AreEqual(LoginDayStatus.ReadyToClaim, kit.LoginCalendars.DayStatus("week", day));
                Assert.AreEqual(day, kit.LoginCalendars.TryClaim("week"));
                Assert.AreEqual(0, kit.LoginCalendars.TryClaim("week"));
                Assert.AreEqual(LoginDayStatus.Claimed, kit.LoginCalendars.DayStatus("week", day));
                kit = Open();
                Assert.AreEqual(0, kit.LoginCalendars.TryClaim("week"));
                _clock.UtcNow = _clock.UtcNow.AddDays(1);
            }
            Assert.AreEqual(28, kit.Wallet.Get("gem"));
            Assert.AreEqual(LoginDayStatus.Locked, kit.LoginCalendars.DayStatus("week", 7));
            Assert.AreEqual(1, kit.LoginCalendars.TryClaim("week"));
        }

        [Test]
        public void LoginThatDoesNotRepeatEndsAfterTheLastDay()
        {
            _calendars = new[] { Week(repeats: false) };
            var kit = Open();
            for (var day = 1; day <= 7; day++, _clock.UtcNow = _clock.UtcNow.AddDays(1)) Assert.AreEqual(day, kit.LoginCalendars.TryClaim("week"));
            Assert.IsFalse(kit.LoginCalendars.CanClaim("week"));
            Assert.AreEqual(LoginDayStatus.Claimed, kit.LoginCalendars.DayStatus("week", 7));
        }

        [TestCase(false, 3)]
        [TestCase(true, 1)]
        public void AMissedLoginDayCarriesOnOrRestarts(bool restarts, int expectedDay)
        {
            _calendars = new[] { Week(restarts: restarts) };
            var kit = Open();
            kit.LoginCalendars.TryClaim("week");
            _clock.UtcNow = _clock.UtcNow.AddDays(1);
            Assert.AreEqual(2, kit.LoginCalendars.TryClaim("week"));
            _clock.UtcNow = _clock.UtcNow.AddDays(2);
            Assert.AreEqual(expectedDay, kit.LoginCalendars.TryClaim("week"));
        }

        [Test]
        public void MovingTheClockBackGivesNoLoginReward()
        {
            _calendars = new[] { Week() };
            var kit = Open();
            kit.LoginCalendars.TryClaim("week");
            _clock.UtcNow = _clock.UtcNow.AddDays(-2);
            Assert.AreEqual(0, kit.LoginCalendars.TryClaim("week"));
        }

        [Test]
        public void TimedGiftComesBackAfterItsWait()
        {
            _gifts = new[] { new TimedGiftDefinition("gift", TimeSpan.FromHours(8), new[] { new Reward("coin", 30) }) };
            var kit = Open();
            Assert.IsTrue(kit.RedDots.IsOn("gifts"));
            Assert.IsTrue(kit.TimedGifts.TryClaim("gift"));
            Assert.IsFalse(kit.RedDots.IsOn("gifts"));

            kit = Open();
            Assert.AreEqual(TimeSpan.FromHours(8), kit.TimedGifts.TimeLeft("gift"));
            _clock.UtcNow = _clock.UtcNow.AddHours(8).AddTicks(-1);
            Assert.IsFalse(kit.TimedGifts.TryClaim("gift"));
            _clock.UtcNow = _clock.UtcNow.AddTicks(1);
            kit.Refresh();
            Assert.IsTrue(kit.RedDots.IsOn("gifts"));
            Assert.IsTrue(kit.TimedGifts.TryClaim("gift"));
            Assert.AreEqual(60, kit.Wallet.Get("coin"));
        }

        [Test]
        public void MovingTheClockBackNeverLocksATimedGiftForLongerThanItsWait()
        {
            _gifts = new[] { new TimedGiftDefinition("gift", TimeSpan.FromHours(8), new[] { new Reward("coin", 30) }) };
            var kit = Open();
            _clock.UtcNow = _clock.UtcNow.AddDays(30);
            kit.TimedGifts.TryClaim("gift");
            _clock.UtcNow = _clock.UtcNow.AddDays(-30);
            Assert.IsFalse(kit.TimedGifts.TryClaim("gift"));
            Assert.AreEqual(TimeSpan.FromHours(8), kit.TimedGifts.TimeLeft("gift"));
            _clock.UtcNow = _clock.UtcNow.AddHours(8);
            Assert.IsTrue(kit.TimedGifts.TryClaim("gift"));
        }

        [Test]
        public void WrongSettingsAreRefused()
        {
            Assert.Throws<ArgumentException>(() => Open(Goal("same", 1, ResetPeriod.Daily), Goal("same", 1, ResetPeriod.Daily)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Goal("zero", 0, ResetPeriod.Daily));
            Assert.Throws<ArgumentException>(() => Open().Goals.TryClaim("missing"));
        }
    }
}
