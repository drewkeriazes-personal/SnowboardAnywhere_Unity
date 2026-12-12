using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>FEAT-488: -time over the Time of day setting, set and cleared live from the dev console.</summary>
    public class SkyClockTimeTests
    {
        static readonly DateTime Noon = new DateTime(2026, 2, 10, 19, 0, 0, DateTimeKind.Utc);

        [Test]
        public void TimeWinsOverTheSettingUntilCleared()
        {
            var clock = new SkyClock(-106.37, 39.6, 200, 35) { Setting = SkyClock.Mode.Hour, SettingHour = 9 };
            clock.SetTime(false, 16.5);
            Assert.That((clock.Hour(Noon), clock.Live), Is.EqualTo((16.5, false)), "-time 16.5");
            clock.SetTime(true, null);
            Assert.That(clock.Live, Is.True, "-time now: the real clock");
            clock.SetTime(false, null);
            Assert.That((clock.Hour(Noon), clock.TimeParam), Is.EqualTo((9.0, (SkyClock.Mode?)null)), "reset: the setting");
        }
    }
}
