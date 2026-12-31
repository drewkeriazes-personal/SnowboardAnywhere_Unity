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
    /// The menu riders on a shared cycle (index.json `cast`), and Vail's own: four friends who drop in together, doing tricks,
    /// and again on their next lap, over the real takes, the shot's frame and the terrain. TheGroup prints when each is in view.
    /// </summary>
    public sealed class AttractCastTests
    {
        const int Friends = 4;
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
        public void VailsRidersComeInFromOutsideTheFrame()
        {
            var a = Vail(out var shot);
            foreach (var g in Fitted(a, new ShotView(shot.Pose(0), VailEyeGround, null)))
                Assert.False(g.fadeIn, $"{g.file} starts in frame: it would fade in from nothing");
        }

        static bool Down(ReplaySample s) => (s.f & 4) != 0;
        static bool InAir(ReplaySample s) => (s.f & 1) == 0;
        /// <summary>more than half his weight on an end, + the nose</summary>
        static bool Pressed(ReplaySample s) => Math.Abs(s.ln) > 0.5;
        /// <summary>the board off the way he is going (rad)</summary>
        static double Off(ReplaySample s) => RiderMath.Wrap(s.h - Math.Atan2(s.vx, s.vy));
        /// <summary>in the air, on an end, or the board past across, which no turn or speed check does</summary>
        static bool Tricking(ReplaySample s) => InAir(s) || Pressed(s) || Math.Cos(Off(s)) < 0;

        /// <summary>how far the board comes round in one go on a pressed nose (degrees)</summary>
        static double NoseTurn(AttractGhost g)
        {
            double turned = 0, most = 0;
            var all = g.take.replay.samples;
            for (int i = 1; i < all.Count; i++)
            {
                turned = !InAir(all[i]) && all[i].ln > 0.5 ? turned + RiderMath.Wrap(Off(all[i]) - Off(all[i - 1])) : 0;
                most = Math.Max(most, Math.Abs(turned) * 180 / Math.PI);
            }
            return most;
        }

        [Test]
        public void EveryFriendDoesATrickNearTheMenusEyeAndStaysUp()
        {
            var a = Vail(out var shot);
            var view = new ShotView(shot.Pose(0), VailEyeGround, null);
            foreach (var g in a.ghosts)
            {
                var all = g.take.replay.samples;
                Assert.False(all.Any(Down), $"{g.file} falls");
                double near = all.Count(s => Tricking(s) && view.InFrame(s.x, s.y, s.z + 1) && view.Distance(s.x, s.y, s.z) < 60)
                    * Replay.SAMPLE_STEPS * Tuning.Step;
                Assert.That(near, Is.GreaterThan(0.5), $"{g.file}: seconds of tricks within 60 m of the eye");
            }
            Assert.That(a.ghosts.Max(NoseTurn), Is.GreaterThan(300), "one of them is a 360 on the nose");
        }

        [Test]
        public void TheFriendsDoNotAllTrickAtOnce()
        {
            var a = Vail(out var shot);
            var riders = Fitted(a, new ShotView(shot.Pose(0), VailEyeGround, null));
            for (double t = 0; t < 2 * riders[0].every; t += Step / 2)
            {
                int busy = riders.Select(g => g.poseAt(t)).Count(s => s != null && Tricking(s));
                Assert.That(busy, Is.LessThan(Friends), $"tricks at {t:F1} s");
            }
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
        public void TheGroup(double drift)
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
            double cycle = riders[0].every, first = double.NaN, empty = 0;
            var seen = riders.ToDictionary(g => g.file, _ => "");
            // each time the frame fills from empty: how many came, how long all of them were in it, how far apart they got then
            var groups = new List<(double from, HashSet<string> who, double together, double spread)>();
            for (double t = 0; double.IsNaN(first) ? t < cycle : t < first + 2 * cycle - Step; t += Step)
            {
                var here = new List<(string file, double x, double y)>();
                foreach (var g in riders)
                {
                    var s = g.poseAt(t);
                    bool sees = s != null && view.Sees(s.x, s.y, s.z);
                    if (sees) here.Add((g.file, s.x, s.y));
                    bool open = seen[g.file].EndsWith("-");
                    if (sees != open) seen[g.file] += sees ? $" {t:F1}-" : $"{t:F1}";
                }
                if (here.Count == 0) { empty += Step; continue; }
                if (double.IsNaN(first)) first = t;
                if (groups.Count == 0 || empty >= 2) groups.Add((t, new HashSet<string>(), 0, 0));
                empty = 0;
                var now = groups[groups.Count - 1];
                now.who.UnionWith(here.Select(r => r.file));
                if (here.Count == Friends)
                {
                    now.together += Step;
                    now.spread = Math.Max(now.spread, here.Max(r => here.Max(o => Geom2D.Length(r.x - o.x, r.y - o.y))));
                }
                groups[groups.Count - 1] = now;
            }
            foreach (var g in riders) TestContext.WriteLine($"{g.file,-20} sets off {g.delay,4:F1}, in view{seen[g.file]}");
            foreach (var g in groups)
                TestContext.WriteLine($"a group at {g.from:F1}: {g.who.Count}, together {g.together:F1} s, {g.spread:F0} m apart at most");
            Assert.That(first, Is.LessThan(6), "they are soon in");
            Assert.AreEqual(2 * riders.Count / Friends, groups.Count, "a gap with nobody in it between one group and the next");
            foreach (var g in groups)
            {
                Assert.AreEqual(Friends, g.who.Count, $"the group at {g.from:F1} s");
                Assert.That(g.together, Is.GreaterThan(6), $"seconds all in view together, from {g.from:F1} s");
                Assert.That(g.spread, Is.LessThan(60), $"metres from one to another, from {g.from:F1} s");
            }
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
