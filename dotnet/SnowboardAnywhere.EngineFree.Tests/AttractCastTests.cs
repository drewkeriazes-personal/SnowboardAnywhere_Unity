using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The menu riders that take turns (index.json `cast`), and Vail's own: one or two close at a time and three or four far
    /// out, over the real takes, the shot's frame and the terrain. TheTurns prints when each rider is in view.
    /// </summary>
    public sealed class AttractCastTests
    {
        /// <summary>nearer than this is close: where AttractGhosts starts to draw a rider as far (its LodM)</summary>
        const double Close = 250;
        const double Apart = 2.5, Step = 0.25;
        /// <summary>the snow under Vail's menu eye in the pack (m), so the frame is known without one</summary>
        const double VailEyeGround = 3428.99;

        static string GameAttract => Path.Combine(Repo.StreamingAssets, "attract");

        static AttractContent Vail(out AttractShot shot)
        {
            var a = AttractContent.From(AttractEntry.find(GameAttract, "vail", null));
            shot = a.Shot("Vail", 0, 0, 0);
            return a;
        }

        /// <summary>the riders with their windows fitted where the menu goes live, as AttractGhosts.Restart does</summary>
        static List<AttractGhost> Fitted(AttractContent a, ShotView start)
        {
            foreach (var g in a.ghosts) g.fitWindow(s => start.InFrame(s.x, s.y, s.z + 1));
            return a.ghosts;
        }

        static JObject VailEntry => (JObject)JObject.Parse(File.ReadAllText(Path.Combine(GameAttract, "index.json")))["vail"];

        [Test]
        public void EveryVailRiderIsInTheCastOnOneCycle()
        {
            var entry = VailEntry;
            var delays = (JObject)entry["cast"]["delay"];
            Assert.That(delays.Properties().Select(p => p.Name), Is.EquivalentTo(entry["ghosts"].Select(g => (string)g)),
                "ghosts and cast.delay name the same takes");
            var riders = Vail(out _).ghosts;
            Assert.AreEqual(delays.Count, riders.Count, "every take loads");
            foreach (var g in riders)
                Assert.AreEqual(((double)entry["cast"]["every"], (double)delays[g.file]), (g.every, g.delay),
                    $"{g.file}: a take longer than the cycle ({g.dur:F1} s) would drift off it");
        }

        [Test]
        public void VailsCloseRidersComeInFromOutsideTheFrame()
        {
            var a = Vail(out var shot);
            var view = new ShotView(shot.Pose(0), VailEyeGround, null);
            var close = Fitted(a, view).Where(g => g.take.replay.samples.Any(s => view.InFrame(s.x, s.y, s.z + 1)
                && view.Distance(s.x, s.y, s.z) < Close)).ToList();
            Assert.That(close.Count, Is.InRange(4, 6), "the riders who take turns");
            foreach (var g in close) Assert.False(g.fadeIn, $"{g.file} starts in frame: it would fade in from nothing");
        }

        [Test]
        public void NoTwoVailRidersInFrameMeet()
        {
            var a = Vail(out var shot);
            var view = new ShotView(shot.Pose(0), VailEyeGround, null);
            var riders = Fitted(a, view);
            for (double t = 0; t < 2 * riders[0].every; t += Step / 2)
            {
                var at = riders.Select(g => (g.file, s: g.poseAt(t))).Where(r => r.s != null).ToList();
                for (int i = 0; i < at.Count; i++)
                    for (int j = 0; j < i; j++)
                        Assert.That(Geom2D.Length(at[i].s.x - at[j].s.x, at[i].s.y - at[j].s.y, at[i].s.z - at[j].s.z),
                            Is.GreaterThan(Apart), $"{at[i].file} and {at[j].file} at {t:F1} s");
            }
        }

        /// <summary>at both ends of the camera's drift, the start being all of it with Reduce motion on</summary>
        [TestCase(0)]
        [TestCase(0.5)]
        public void TheTurns(double drift)
        {
            var pack = PackReader.Load(Repo.PackDir("vail"));
            var stream = new PackStream(pack, _ => { });
            var ground = new RideSession(stream).RiderGround;
            var a = Vail(out var shot);
            ShotView View(double t)
            {
                var p = shot.Pose(t);
                return new ShotView(p, stream.GroundNow(p.x, p.y), ground);
            }
            var start = View(0);
            var view = View(drift * shot.period);
            Assert.AreEqual(VailEyeGround, start.Z - shot.eye, 0.5, "the ground the tests without a pack use");
            AttractRide.Preload(pack.Fine, a.ghosts.SelectMany(g => g.take.replay.samples.Select(s => (s.x, s.y))).ToList(), start);

            var riders = Fitted(a, start);
            double cycle = riders[0].every, first = double.NaN;
            var seen = riders.ToDictionary(g => g.file, _ => "");
            var wrong = new List<string>();
            // from the first arrival through two cycles: the first lap, when some have yet to set off, and every one after
            for (double t = 0; double.IsNaN(first) ? t < cycle : t < first + 2 * cycle; t += Step)
            {
                int close = 0, far = 0;
                foreach (var g in riders)
                {
                    var s = g.poseAt(t);
                    bool sees = s != null && view.Sees(s.x, s.y, s.z);
                    double d = sees ? view.Distance(s.x, s.y, s.z) : 0;
                    if (sees && d < Close) close++; else if (sees) far++;
                    bool open = seen[g.file].EndsWith("-");
                    if (sees != open) seen[g.file] += sees ? $" {t:F1}-" : $"{t:F1}";
                }
                if (double.IsNaN(first) && close > 0) first = t;
                if (!double.IsNaN(first) && (close < 1 || close > 2 || far < 3 || far > 4)) wrong.Add($"{t:F1} s: {close} close, {far} far");
            }
            foreach (var g in riders) TestContext.WriteLine($"{g.file,-26} sets off {g.delay,4:F1}, in view{seen[g.file]}");
            Assert.That(first, Is.LessThan(6), "the first rider is soon in");
            Assert.IsEmpty(wrong, "one or two close and three or four far");
        }

        static AttractGhost Loaded(string cast)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-cast-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "r"));
            File.WriteAllText(Path.Combine(dir, "index.json"), "{\"r\": {\"ghosts\": [\"a.json\"]" + cast + "}}");
            File.WriteAllText(Path.Combine(dir, "r", "a.json"),
                "{\"version\": 1, \"delay\": 3, \"every\": 20, \"samples\": [{\"t\": 0}, {\"t\": 10}]}");
            try { return AttractEntry.find(dir, "r", null).load().Single(); }
            finally { Directory.Delete(dir, true); }
        }

        [TestCase(", \"cast\": {\"every\": 30, \"delay\": {\"a.json\": 5}}", 5, 30, TestName = "TheCastGoesOverTheTakesOwnTiming")]
        [TestCase(", \"cast\": {\"delay\": {\"a.json\": 5}}", 5, 20, TestName = "ACastWithNoCycleKeepsTheTakes")]
        [TestCase(", \"cast\": {\"every\": 30, \"delay\": {\"b.json\": 5}}", 3, 20, TestName = "ATakeOutsideTheCastKeepsItsOwn")]
        [TestCase("", 3, 20, TestName = "NoCastPlaysAsBefore")]
        [TestCase(", \"cast\": 7", 3, 20, TestName = "ACastThatIsNoObjectIsIgnored")]
        [TestCase(", \"cast\": {\"every\": \"x\", \"delay\": {\"a.json\": \"y\"}}", 3, 20, TestName = "TimesThatAreNoNumbersAreIgnored")]
        public void Timing(string cast, double delay, double every)
        {
            var g = Loaded(cast);
            Assert.AreEqual((delay, every), (g.delay, g.every));
        }
    }
}
