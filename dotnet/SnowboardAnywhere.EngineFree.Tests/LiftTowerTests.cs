using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using LiftKind = SnowboardAnywhere.Sim.LiftKind;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// FEAT-441 (U-52): the lifts against TS world/Lifts.ts, from fixtures/lifts/towers.json (printed in Node from the TS
    /// checkout; the generator is in the PR). Every lift of vail and bigsky with no ground loaded (the pack's towers, else
    /// the contract spacing); then Pete's Express and the Lone Peak Tram with the tiles under their line loaded (coarse to
    /// far, then fine too), which adds the clearance towers, with their carriers and seats. TS's tower and carrier numbers
    /// are float32 (instance matrices), so they agree to 1 mm; the seats are doubles and agree to 1e-6 m. Needs the packs
    /// (SBA_PACKS, else packs/ beside the checkout); a missing pack is skipped. The maze ropes are Lifts.Tests.
    /// </summary>
    public sealed class LiftTowerTests
    {
        const double TolF32 = 1e-3, Tol = 1e-6;

        static Dictionary<string, object> fixture;

        static Dictionary<string, object> Fixture()
        {
            return fixture ?? (fixture = Repo.Fixture("lifts", "towers.json"));
        }

        static Dictionary<string, object> Expected(string slug) => (Dictionary<string, object>)((Dictionary<string, object>)Fixture()["packs"])[slug];

        static PackReader Pack(string slug)
        {
            return PackReader.Load(Repo.PackDir(slug));
        }

        static readonly LiftTowerRule Towers = Repo.Contract.LiftTowers;

        static double D(object o) => (double)o;
        static double[] V(object o) => ((List<object>)o).Select(D).ToArray();

        static void AssertTowers(LiftRuntime rt, Dictionary<string, object> want, string what)
        {
            var w = ((List<object>)want["towers"]).Select(V).ToList();
            Assert.AreEqual(w.Count, rt.towers.Count, $"{what}: tower count");
            for (int i = 0; i < w.Count; i++)
                for (int k = 0; k < 4; k++)
                    Assert.That(rt.towers[i][k], Is.EqualTo(w[i][k]).Within(TolF32), $"{what}: tower {i} [{"x y zGround height".Split(' ')[k]}]");
        }

        [TestCase("vail"), TestCase("bigsky")]
        public void EveryLiftWithNoGroundMatchesTs(string slug)
        {
            var r = Pack(slug);
            var want = (List<object>)Expected(slug)["level0"];
            var lifts = r.Features.Lifts.Where(l => l.Stations != null && l.Stations.Length >= 2).ToList();
            Assert.AreEqual(want.Count, lifts.Count, "lift count");
            int towers = 0;
            for (int i = 0; i < lifts.Count; i++)
            {
                var w = (Dictionary<string, object>)want[i];
                var rt = LiftRuntime.Build(lifts[i], (x, y) => double.NaN, Towers);
                Assert.AreEqual((string)w["kind"], rt.kind.ToString(), $"{lifts[i].Name}: kind");
                AssertTowers(rt, w, $"{slug} {lifts[i].Name}");
                towers += rt.towers.Count;
            }
            TestContext.WriteLine($"LiftTowerTests: {slug} {lifts.Count} lifts, {towers} towers equal to TS");
        }

        [TestCase("vail", "level1"), TestCase("vail", "level2"), TestCase("bigsky", "level1"), TestCase("bigsky", "level2")]
        public void NamedLiftOnLoadedGroundMatchesTs(string slug, string lv)
        {
            var r = Pack(slug);
            var tileErrors = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var stream = new PackStream(r, tileErrors.Enqueue);
            foreach (Dictionary<string, object> w in (List<object>)Expected(slug)[lv])
            {
                var f = r.Features.Lifts.First(l => l.Name == (string)w["name"]);
                double x0 = f.Stations.Min(p => p[0]) - 30, y0 = f.Stations.Min(p => p[1]) - 30, x1 = f.Stations.Max(p => p[0]) + 30, y1 = f.Stations.Max(p => p[1]) + 30;
                var sets = r.Sets.Where(s => s != r.Fine || lv == "level2").ToList();
                while (sets.Count(s => !stream.Request(s, x0, y0, x1, y1)) > 0) { stream.Apply(); System.Threading.Thread.Sleep(2); }
                var rt = LiftRuntime.Build(f, (x, y) => LiftRuntime.RealGround(r, x, y), Towers);
                string what = $"{slug} {f.Name} {lv}";
                AssertTowers(rt, w, what);
                Assert.That(rt.length, Is.EqualTo(D(w["length"])).Within(Tol), $"{what}: cable length");
                Assert.AreEqual((int)D(w["nCarriers"]), rt.nCarriers, $"{what}: carriers");
                Assert.That(rt.offset, Is.EqualTo(D(w["offset"])).Within(Tol), $"{what}: carrier phase");
                Assert.That(rt.riderDrop, Is.EqualTo(D(w["riderDrop"])).Within(Tol), $"{what}: rider drop");
                Assert.AreEqual((bool)w["upFromA"], rt.upFromA, $"{what}: upFromA");
                Assert.AreEqual((int)D(w["curve"]), rt.curve.Length, $"{what}: cable points");
                for (int k = 0; k < 3; k++)
                {
                    Assert.That(rt.bottom[k], Is.EqualTo(V(w["bottom"])[k]).Within(Tol), $"{what}: bottom[{k}]");
                    Assert.That(rt.top[k], Is.EqualTo(V(w["top"])[k]).Within(Tol), $"{what}: top[{k}]");
                }
                Assert.That(rt.towerUp, Is.EqualTo(V(w["towerUp"])).Within(Tol), $"{what}: towerUp");
                var o = new double[3];
                foreach (var kv in (Dictionary<string, object>)w["carriers"])
                {
                    var c = ((List<object>)kv.Value).Select(V).ToList();
                    for (int i = 0; i < c.Count; i++)
                    {
                        int side = rt.CarrierAt(i, double.Parse(kv.Key), o);
                        // a gondola's rope back is further out than TS's, whose cabins all but touch as they pass
                        if (rt.kind == LiftKind.gondola && side > 0 != rt.upFromA)
                            for (int k = 0; k < 2; k++) o[k] -= side * rt.lateral[k] * (LiftRuntime.GONDOLA_GAUGE - 3.2);
                        for (int k = 0; k < 3; k++) Assert.That(o[k], Is.EqualTo(c[i][k]).Within(TolF32), $"{what}: carrier {i} at t {kv.Key} [{k}]");
                    }
                }
                foreach (var s in ((List<object>)w["seats"]).Select(V))
                {
                    rt.SeatAt(s[0], o);
                    for (int k = 0; k < 3; k++) Assert.That(o[k], Is.EqualTo(s[k + 1]).Within(Tol), $"{what}: seat at {s[0]} m [{k}]");
                }
                TestContext.WriteLine($"LiftTowerTests: {what}: {rt.towers.Count} towers, {rt.nCarriers} carriers equal to TS; towers (x, y, zGround, height): " +
                    string.Join(" ", rt.towers.Select(t => $"({t[0]:F3}, {t[1]:F3}, {t[2]:F3}, {t[3]})")));
            }
            Assert.IsEmpty(tileErrors, "every tile read");
        }

        /// <summary>a line with no pylons takes its spacing, heights and gondola types from the contract it is given</summary>
        [Test]
        public void TowerRuleComesFromTheContract()
        {
            var lift = new LiftFeature
            {
                Name = "pylonless chair", Type = "chair_lift", Towers = new double[0][],
                Stations = new[] { new[] { 0.0, 0, 2500 }, new[] { 0.0, 1000, 2800 } },
            };
            string copy = Path.Combine(Repo.StreamingAssets, PackContract.RelativePath);
            var o = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(copy));
            o["liftTowers"]["spacing"] = Towers.Spacing / 2;
            o["liftTowers"]["chairHeight"] = 20.0;
            o["liftTowers"]["gondolaTypes"] = new Newtonsoft.Json.Linq.JArray(lift.Type);
            var rule = PackContract.Parse(o.ToString()).LiftTowers;
            var shipped = LiftRuntime.Build(lift, (x, y) => double.NaN, Towers);
            var other = LiftRuntime.Build(lift, (x, y) => double.NaN, rule);
            Assert.That(other.kind, Is.EqualTo(LiftKind.gondola), "gondola types");
            Assert.That(other.towers.Count, Is.GreaterThan(shipped.towers.Count), "spacing");
            Assert.That(shipped.towers.Count, Is.EqualTo((int)Math.Floor(1000 / Towers.Spacing) - 1), "towers between the stations");
            Assert.That(shipped.towers.All(t => t[3] == Towers.ChairHeight), "the shipped chair height");
        }
    }
}
