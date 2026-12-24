using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the carriers a camera draws are the ones that asking every carrier on every lift in Vail would pick</summary>
    public sealed class LiftSpansTests
    {
        const double Shadows = 460, Reach = 3;

        static List<LiftRuntime> Lifts(double[] shifts = null)
        {
            var lifts = BuiltTests.Pack("vail").Lifts.Where(f => f.Stations?.Length > 1)
                .Select(f => LiftRuntime.Build(f, (x, y) => double.NaN, Repo.Contract.LiftTowers)).Where(l => l.nCarriers > 0).ToList();
            for (int i = 0; i < lifts.Count; i++) lifts[i].shift = shifts?[i % shifts.Length] ?? 0;
            return lifts;
        }

        /// <summary>a camera's sides, looking level toward `heading` (radians from north), 16:9</summary>
        static List<(Float3 normal, double distance)> Sides(Float3 eye, double heading, double tan)
        {
            Float3 ahead = new Float3((float)Math.Sin(heading), 0, (float)Math.Cos(heading)), up = Float3.Up,
                right = BuiltMesh.Cross(up, ahead);
            float across = (float)(tan * 16 / 9), high = (float)tan;
            (Float3, double) Through(Float3 normal) => (normal, -BuiltMesh.Dot(normal, eye));
            return new List<(Float3, double)>
            {
                Through((ahead * across + right).Normalized), Through((ahead * across - right).Normalized),
                Through((ahead * high + up).Normalized), Through((ahead * high - up).Normalized),
                (ahead, -BuiltMesh.Dot(ahead, eye) - 0.3), (-ahead, BuiltMesh.Dot(ahead, eye) + 20000),
            };
        }

        [TestCase(60, false)]
        [TestCase(20, false)]
        [TestCase(60, true)]
        public void ACameraGetsTheCarriersItNeedsWhereTheyAreAndNoneTwice(double lens, bool flat)
        {
            double tan = Math.Tan(lens * Math.PI / 360);
            var lifts = Lifts(new[] { 0, 7.3, -412.8 });
            var spans = lifts.Select(l => new LiftSpans(l)).ToList();
            var view = new BuiltView();
            var seen = new SeenCarrier[1];
            var random = new Random(866);
            long needed = 0, drawn = 0, all = 0;
            for (int shot = 0; shot < 40; shot++)
            {
                double time = shot == 0 ? 0 : random.NextDouble() * 20000;
                var by = lifts[random.Next(lifts.Count)];
                var c = by.curve[random.Next(by.curve.Length)];
                var eye = WorldFrame.Point(c[0] + random.Next(-300, 300), c[1] + random.Next(-300, 300), c[2] + random.Next(-12, 40));
                double shadows = shot % 4 == 3 ? 0 : Shadows;
                var sides = Sides(eye, random.NextDouble() * 2 * Math.PI, tan);
                view.Look(eye, tan, shadows, flat ? 900 : 0);
                for (int i = 0; i < 6; i++) view.Side(i, sides[i].normal, sides[i].distance);
                for (int i = 0; i < lifts.Count; i++)
                {
                    var l = lifts[i];
                    int hidden = shot % 3 == 0 ? random.Next(l.nCarriers) : -1;
                    int n = spans[i].See(view, time, hidden, Reach, ref seen);
                    (all, drawn) = (all + l.nCarriers, drawn + n);
                    var left = seen.Take(n).ToLookup(s => ((int)Math.Floor(s.X), (int)Math.Floor(s.Z), s.Side));
                    int matched = 0;
                    var at = new double[3];
                    for (int k = 0; k < l.nCarriers; k++)
                    {
                        int side = l.CarrierAt(k, time, at);
                        var p = WorldFrame.Point(at[0], at[1], at[2]);
                        double d = (p - eye).Magnitude;
                        var got = Enumerable.Range(-1, 3).SelectMany(x => Enumerable.Range(-1, 3).SelectMany(z =>
                            left[((int)Math.Floor(p.X) + x, (int)Math.Floor(p.Z) + z, side)])).Where(s =>
                            Math.Abs(s.X - p.X) + Math.Abs(s.Y - p.Y) + Math.Abs(s.Z - p.Z) < 0.005).ToList();
                        string what = $"shot {shot}, {l.feature.Name}, carrier {k} of {l.nCarriers} at {d:F1} m";
                        if (got.Count > (k == hidden ? 0 : 1)) Assert.Fail($"{what}: drawn {got.Count} times");
                        matched += got.Count;
                        bool need = k != hidden
                            && (shadows > 0 && d < shadows || sides.All(s => BuiltMesh.Dot(s.normal, p) + s.distance > 0));
                        if (need) needed++;
                        if (need && got.Count == 0) Assert.Fail($"{what}: not drawn");
                        if (got.Count == 0) continue;
                        int want = flat ? 1 << BuiltDetail.At(900 / tan, tan)
                            : Enumerable.Range(0, BuiltDetail.Levels).Where(v => BuiltDetail.Drawn(v, d, tan)).Sum(v => 1 << v);
                        // on the very edge of a level the two may round apart
                        bool edge = Enumerable.Range(0, BuiltDetail.Levels).Any(v => Math.Abs(BuiltDetail.Reach(v, tan).from - d) < 0.01
                            || Math.Abs(BuiltDetail.Reach(v, tan).to - d) < 0.01);
                        if (!flat && edge) continue;
                        if (got[0].Levels != want) Assert.Fail($"{what}: levels {got[0].Levels}, not {want}");
                    }
                    if (matched != n) Assert.Fail($"shot {shot}, {l.feature.Name}: {n - matched} drawn where no carrier is");
                }
            }
            TestContext.WriteLine($"{lens} degree lens{(flat ? ", flat" : "")}: {needed:N0} needed, {drawn:N0} drawn of {all:N0}");
            Assert.That(needed, Is.GreaterThan(1000));
            Assert.That(drawn, Is.LessThan(all / 2), "what the camera does not need is passed over");
        }
    }
}
