using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>The pump as drawn: the solved hips and knees over crests and dips, in the chase view and in first person.</summary>
    public sealed class PumpPoseTests
    {
        const float Dt = 1 / 60f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>
        /// the lowest and the highest his drawn hips stand over the board, and the sharpest and widest his front knee bends (degrees),
        /// over the middle three of five rollers
        /// </summary>
        (float low, float high, float bent, float open) Over(PumpTune tune, bool goofy, bool firstPerson)
        {
            var g = new Plane7();
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0, PumpTune = tune, Goofy = goofy };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Z = g.groundHeight(0, 0);
            r.Vy = r.Speed = 10;
            r.Vz = -10 * Plane7.Fall;
            var root = new GameObject("view");
            made.Add(root);
            var view = new RiderView(root.transform) { Ground = g, FirstPerson = firstPerson };
            var input = new Sim.Input();
            float low = float.MaxValue, high = float.MinValue, bent = float.MaxValue, open = float.MinValue;
            for (int i = 0; i < 20 * 60 && r.Y < Plane7.Top + 56; i++)
            {
                r.Update(Dt, input);
                r.ApplyRenderPose();
                view.Update(r, Dt, false, false);
                r.RestoreSimPose();
                if (r.Y < Plane7.Top + 14) continue;
                float hips = Vector3.Dot(view.Rig[RiderRig.B.Hips].position - view.Rig.board.position, view.Rig.board.up);
                low = Mathf.Min(low, hips); high = Mathf.Max(high, hips);
                Vector3 hip = view.Rig[RiderRig.B.LeftUpLeg].position, knee = view.Rig[RiderRig.B.LeftLeg].position;
                float bend = Vector3.Angle(hip - knee, view.Rig[RiderIK.Foot[0]].position - knee);
                bent = Mathf.Min(bent, bend); open = Mathf.Max(open, bend);
            }
            Assert.Greater(r.Y, Plane7.Top + 55, "over them");
            return (low, high, bent, open);
        }

        /// <summary>five 1 m rollers of 14 m on a 7 degree hill, as built snow</summary>
        sealed class Plane7 : IGround
        {
            public const double Fall = 0.1228, Top = 10;
            readonly RollerShape _rollers = new RollerShape(0, Top, 0);
            public double groundHeight(double x, double y, double z = double.NaN) => -Fall * y + _rollers.Offset(x, y, out _, out _);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                _rollers.Offset(x, y, out double gx, out double gy);
                gy -= Fall;
                double l = System.Math.Sqrt(gx * gx + gy * gy + 1);
                o[0] = -gx / l; o[1] = -gy / l; o[2] = 1 / l;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) { line[0] = 0; return 0; }
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        [Test]
        public void HisHipsAndKneesWorkOverTheRollers([Values] bool goofy, [Values] bool firstPerson)
        {
            var with = Over(PumpTune.Real, goofy, firstPerson);
            var without = Over(PumpTune.Off, goofy, firstPerson);
            Debug.Log($"pump, {(firstPerson ? "first person" : "chase")}, goofy {goofy}: "
                + $"hips {with.low:F2} to {with.high:F2} m over the board, "
                + $"knee {with.bent:F0} to {with.open:F0} deg; "
                + $"without: {without.low:F2} to {without.high:F2} m, {without.bent:F0} to {without.open:F0} deg");
            Assert.Greater(with.high - with.low, without.high - without.low + 0.15f, "the hips rise and drop");
            Assert.Greater(with.open - with.bent, without.open - without.bent + 15, "on his knees");
            Assert.Greater(with.low, 0.3f, "never down on the deck");
        }

        [Test]
        public void AMogulFieldsKneesAreItsOwn()
        {
            // on a full field the absorb moves the hips, so the pump's own offset must not: the same pose with and without it
            var p = new BumpPlane(16, 0.61) { Groomed = 1 };
            var r = new Rider(p, null);
            r.Reset(0, 0, System.Math.PI, 1);
            var root = new GameObject("views");
            made.Add(root);
            RiderView one = new RiderView(root.transform) { Bumps = p }, other = new RiderView(root.transform) { Bumps = p };
            var input = new Sim.Input();
            for (int i = 0; i < 6 * 60; i++)
            {
                r.Update(Dt, input);
                r.Legs.Hips = 0;
                one.Update(r, Dt, false, false);
                r.Legs.Hips = -0.3;
                other.Update(r, Dt, false, false);
            }
            Assert.Greater(one.Absorb.Weight, 0.9, "on the field");
            Assert.AreEqual(one.Rig[RiderRig.B.Hips].position.y, other.Rig[RiderRig.B.Hips].position.y, 0.035f);
        }
    }
}
