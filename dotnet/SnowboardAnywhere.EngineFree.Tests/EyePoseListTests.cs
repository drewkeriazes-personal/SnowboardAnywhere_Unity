using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>StillCapture -poses: TS aerial.mjs and views.mjs's view lists read as eye poses</summary>
    public sealed class EyePoseListTests
    {
        static string Temp(string json)
        {
            string f = Path.Combine(Path.GetTempPath(), "sba-poses-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(f, json);
            return f;
        }

        [TestCase("ao.json", 2)]
        [TestCase("rock.json", 6)]
        [TestCase("rock-close.json", 3)]
        [TestCase("snow.json", 2)]
        public void TsViewListsRead(string file, int count)
        {
            var poses = EyePose.FromList(Path.Combine(Repo.Root, "fixtures", "views", file));
            Assert.That(poses, Has.Count.EqualTo(count));
            Assert.That(poses, Has.All.Matches<EyePose>(p => p.fov == 70 && p.eye >= 1.5 && !string.IsNullOrEmpty(p.id)));
        }

        [Test]
        public void AFreeCameraSpotIsDrawnWhereTsDrewIt()
        {
            var p = EyePose.FromList(Path.Combine(Repo.Root, "fixtures", "views", "snow.json"))[0];
            Assert.That((p.id, p.x, p.y, p.h, p.pitch), Is.EqualTo(("h_glint", 1913.0, -1477.0, 160.0, -25.0)));
            Assert.That(p.eye, Is.EqualTo(1.5), "1.2 m asked, but TS's free camera holds 1.5 m over the snow");
        }

        [Test]
        public void AnAerialPoseKeepsItsOwnFovAndEye()
        {
            var poses = EyePose.FromList(Temp(
                "[{ \"label\": \"bowls\", \"x\": -727, \"y\": 524, \"h\": 180, \"pitch\": -18, \"fov\": 40, \"eye\": 700 }, { \"x\": 1, \"y\": 2 }]"));
            Assert.That((poses[0].id, poses[0].h, poses[0].pitch, poses[0].fov, poses[0].eye), Is.EqualTo(("bowls", 180.0, -18.0, 40.0, 700.0)));
            Assert.That((poses[1].id, poses[1].h, poses[1].fov, poses[1].eye), Is.EqualTo(("pose2", 0.0, 50.0, 1.7)), "aerial.mjs's defaults");
        }

        [Test]
        public void APoseWithNoPlaceThrowsNamingIt()
        {
            var e = Assert.Throws<InvalidDataException>(() => EyePose.FromList(Temp("[{ \"label\": \"lost\", \"x\": 3 }]")));
            Assert.That(e.Message, Does.Contain("lost has no y"));
        }

        [Test]
        public void AFileThatIsNotAListThrows() =>
            Assert.Throws<InvalidDataException>(() => EyePose.FromList(Temp("{ \"views\": [] }")));
    }
}
