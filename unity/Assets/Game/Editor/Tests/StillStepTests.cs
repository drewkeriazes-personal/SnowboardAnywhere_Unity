using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>StillCapture's feature steps: found in every editor folder, run in the order the stills were built in</summary>
    public sealed class StillStepTests
    {
        [Test]
        public void StepsRunInTheirOrder()
        {
            var steps = StillCapture.Steps();
            Assert.That(steps.Select(s => s.GetType().Name), Is.EqualTo(new[]
            {
                "MogulsStillStep", "TreesStillStep", "SeeThroughStillStep", "MountainShadeStillStep", "RoadsStillStep", "LiftsStillStep",
                "ParkStillStep", "PropsStillStep", "RiderStillStep", "PeopleStillStep", "CrowdStillStep",
                "SkyShadeStillStep",
            }));
            Assert.That(steps.Select(s => s.Order), Is.Unique.And.Ordered);
        }

        [Test]
        public void EachCaptureGetsFreshSteps()
        {
            var first = StillCapture.Steps();
            var second = StillCapture.Steps();
            Assert.That(first.Zip(second, (a, b) => ReferenceEquals(a, b)), Has.None.True);
        }
    }
}
