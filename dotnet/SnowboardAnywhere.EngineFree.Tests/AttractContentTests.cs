using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The menu's attract content read from the game's own attract folder, as Unity passes it from StreamingAssets.</summary>
    public sealed class AttractContentTests
    {
        static string GameAttract => Path.Combine(Repo.StreamingAssets, "attract");

        [Test]
        public void VailsShotsAndTakesComeFromTheGameFolder()
        {
            var a = AttractContent.Load(PackReader.Load(Repo.PackDir("vail")), GameAttract);
            Assert.AreEqual(Path.Combine(GameAttract, "vail"), a.dir);
            Assert.That(a.ghosts, Is.Not.Empty, "the hand-made takes");
            var shot = a.Shot("Vail", 0, 0, 0);
            Assert.AreEqual(("back-bowls", 50.0), (shot.id, shot.fov), "the first of shots.json");
        }

        [Test]
        public void NoEntryFallsBackToTheStart()
        {
            var a = AttractContent.Load(PackReader.Load(Repo.PackDir("synth")), GameAttract);
            Assert.AreEqual(((string)null, 0, 0), (a.dir, a.shots.Count, a.ghosts.Count), "no entry");
            var shot = a.Shot("Synth", 10, 20, System.Math.PI / 2);
            Assert.AreEqual(("start", 10.0, 20.0, 90.0, -10.0, 55.0, 15.0),
                (shot.id, shot.x, shot.y, shot.h, shot.pitch, shot.fov, shot.eye), "downhill from 15 m up");
        }
    }
}
