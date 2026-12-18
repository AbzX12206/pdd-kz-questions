using System;

namespace PddTest.Core.Common
{
    public interface IClock
    {
        DateTime UtcNow { get; }
        DateTime Today { get; }
    }

    public sealed class SystemClock : IClock
    {
        public static SystemClock Instance { get; } = new SystemClock();
        public DateTime UtcNow => DateTime.UtcNow;
        public DateTime Today => DateTime.Now.Date;
    }

    /// <summary>Settable clock for tests.</summary>
    public sealed class ManualClock : IClock
    {
        public ManualClock(DateTime utcNow) { UtcNow = utcNow; }
        public DateTime UtcNow { get; set; }
        public DateTime Today => UtcNow.ToLocalTime().Date;
        public void Advance(TimeSpan by) => UtcNow += by;
    }
}
