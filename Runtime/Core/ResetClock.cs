using System;

namespace ShareFeatureKit
{
    public interface IClock
    {
        DateTime UtcNow { get; }
    }

    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }

    public enum ResetPeriod
    {
        Never = 0,
        Daily = 1,
        Weekly = 2
    }

    /// <summary>
    /// Splits time into numbered days and weeks. All players reset at the same UTC moment,
    /// so changing the phone's time zone gives nothing.
    /// </summary>
    public sealed class ResetClock
    {
        // Day 0 is Monday 1 January 0001.
        private readonly IClock _clock;
        private readonly TimeSpan _resetTimeUtc;
        private readonly int _weekStartOffset;

        public ResetClock(IClock clock, TimeSpan resetTimeUtc = default, DayOfWeek weekStart = DayOfWeek.Monday)
        {
            if (resetTimeUtc < TimeSpan.Zero || resetTimeUtc >= TimeSpan.FromDays(1))
                throw new ArgumentOutOfRangeException(nameof(resetTimeUtc), "Reset time must be from 00:00 to 23:59.");
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _resetTimeUtc = resetTimeUtc;
            _weekStartOffset = ((int)weekStart + 6) % 7;
        }

        public DateTime UtcNow => _clock.UtcNow;

        /// <summary>The number of the current day or week. It goes up by one at each reset.</summary>
        public long CurrentPeriod(ResetPeriod period)
        {
            var day = (UtcNow - _resetTimeUtc).Ticks / TimeSpan.TicksPerDay;
            switch (period)
            {
                case ResetPeriod.Never: return 0;
                case ResetPeriod.Daily: return day;
                case ResetPeriod.Weekly: return (day - _weekStartOffset + 7) / 7;
                default: throw new ArgumentOutOfRangeException(nameof(period));
            }
        }

        /// <summary>Time left until the next reset, for countdown labels. Null when it never resets.</summary>
        public TimeSpan? TimeUntilReset(ResetPeriod period)
        {
            if (period == ResetPeriod.Never) return null;
            var next = CurrentPeriod(period) + 1;
            var day = period == ResetPeriod.Daily ? next : next * 7 - 7 + _weekStartOffset;
            return new DateTime(day * TimeSpan.TicksPerDay, DateTimeKind.Utc) + _resetTimeUtc - UtcNow;
        }
    }
}
