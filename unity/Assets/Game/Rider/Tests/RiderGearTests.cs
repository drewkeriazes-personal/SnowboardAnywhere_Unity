using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The rider view's gear through the shipped RiderView, the sim rider stepped and drawn at the render pose every frame:
    /// the flip in the air (nose down for a front flip, ridden either way round), the skis and poles the ski discipline
    /// rebuilds the rig with (same colours, never drawn turned round, carving, pressing, skating and crashing on them),
    /// skating one-footed on the snowboard (the back boot out on the snow, a print per plant) and the outfit's colours.
    /// </summary>
    public sealed class RiderGearTests
    {
        const double Dt = 1 / 60.0;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View()
        {
            var root = new GameObject("gear check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        static Rider OnThePlane(double deg, IGround ground = null)
        {
            ground ??= new PlaneGround(deg);
            var r = new Rider(ground, null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Z = ground.groundHeight(r.X, r.Y);
            return r;
        }

        static void Step(Rider r, RiderView view, Sim.Input input)
        {
            r.Update(Dt, input);
            r.ApplyRenderPose();
            view.Update(r, (float)Dt, false, false);
            r.RestoreSimPose();
        }

        /// <summary>the drawn board's tips: which is lower in the world, the heading's nose or its tail (m, + the nose lower)</summary>
        static float NoseDrop(RiderView view)
        {
            // three.js -z is the rig's nose; ridden turned round (Facing -1) the heading's nose is the rig's tail
            var nose = view.Rig.board.TransformPoint(RigMath.V(0, 0, -0.7f * view.Facing));
            var tail = view.Rig.board.TransformPoint(RigMath.V(0, 0, 0.7f * view.Facing));
            return tail.y - nose.y;
        }

        [TestCase(false, TestName = "a front flip puts the nose down")]
        [TestCase(true, TestName = "a front flip puts the nose down riding switch")]
        public void AFrontFlipPutsTheNoseDown(bool riddenSwitch)
        {
            var r = OnThePlane(0);
            var view = View();
            var input = new Sim.Input();
            r.Switch = riddenSwitch;
            for (int i = 0; i < 10; i++) Step(r, view, input);
            r.Z += 3; r.Vz = 4; r.OnGround = false;
            Step(r, view, input);
            float level = NoseDrop(view);
            var hipsBefore = view.Rig[B.Hips].position;
            r.Flip = 0.6; r.FlipRate = 0;
            r.ApplyRenderPose();
            view.Update(r, (float)Dt, false, false);
            r.RestoreSimPose();
            float flipped = NoseDrop(view);
            TestContext.WriteLine($"switch {riddenSwitch}: nose drop {level:F2} m level, {flipped:F2} m flipped 0.6 rad");
            Assert.That(flipped - level, Is.GreaterThan(0.6f), "the nose goes down by about 1.4 m sin 0.6");
            Assert.That(Vector3.Distance(view.Rig[B.Hips].position, hipsBefore), Is.LessThan(0.35f),
                "the flip turns about the hips, not the board");
        }

        [Test]
        public void TheSkiDisciplineRebuildsTheRigWithSkisAndPolesInTheSameColours()
        {
            var r = OnThePlane(15);
            var view = View();
            var input = new Sim.Input();
            view.SetOutfit("#00ff00", null, null, "#ff00ff", null);
            Step(r, view, input);
            Assert.That(view.Rig.carriers.Length, Is.EqualTo(1), "a board: one deck under both feet");
            Assert.That(view.Rig.poleL, Is.Null);
            r.Discipline = Discipline.Ski;
            r.Switch = true; // skis are never drawn turned round
            Step(r, view, input);
            var rig = view.Rig;
            Assert.That(rig.discipline, Is.EqualTo(Discipline.Ski));
            Assert.That(rig.carriers.Length, Is.EqualTo(2), "a ski under each foot");
            Assert.That(rig.deck, Is.Null);
            Assert.That(rig.poleL != null && rig.poleR != null, "a pole in each hand");
            Assert.That(rig.poleL.parent, Is.EqualTo(rig[B.LeftHand]));
            Assert.That(view.Facing, Is.EqualTo(1), "skis are never drawn turned round");
            var skiMat = rig.carriers[0].GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Assert.That(skiMat.GetColor("_BaseColor"), Is.EqualTo(Color.magenta), "the skis in the board colour");
            Assert.That(rig.mats[(int)M.Jacket].GetColor("_BaseColor"), Is.EqualTo(Color.green), "the outfit kept");
            r.Discipline = Discipline.Board;
            r.Switch = false;
            Step(r, view, input);
            Assert.That(view.Rig.carriers.Length, Is.EqualTo(1), "back on the snowboard");
            Assert.That(view.Rig.poleL, Is.Null);
        }

        [Test]
        public void TheSkisPointTheWayHeRides()
        {
            var view = View();
            var r = OnThePlane(10);
            r.Discipline = Discipline.Ski;
            Step(r, view, new Sim.Input());
            foreach (var ski in view.Rig.carriers)
            {
                var v = ski.GetComponentInChildren<MeshFilter>().sharedMesh.vertices;
                float front = v.Max(p => p.z), back = v.Min(p => p.z);
                float Width(float end) => v.Where(p => Mathf.Abs(p.z - end) < 0.002f).Max(p => Mathf.Abs(p.x));
                Assert.That(ski.InverseTransformDirection(view.Rig[B.Hips].forward).z, Is.GreaterThan(0.6f), "his front is the ski's +z");
                Assert.That(Width(front), Is.LessThan(0.7f * Width(back)), "the round end is in front");
            }
        }

        [Test]
        public void ASkierCarvesPressesSkatesAndCrashesOnTheSkis()
        {
            var r = OnThePlane(15);
            r.Discipline = Discipline.Ski;
            var view = View();
            var input = new Sim.Input();
            float worstGap = 0;
            void Run(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    Step(r, view, input);
                    if (r.Crashed <= 0) worstGap = Mathf.Max(worstGap, view.FootGap);
                }
            }
            Run(60);
            input.Steer = 1; Run(90);
            input.Steer = -1; Run(90);
            input.Steer = 0; input.Lean = -1; Run(60);
            input.Lean = 1; Run(60);
            input.Lean = 0; input.Tuck = true; Run(60);
            input.Tuck = false;
            Assert.That(worstGap, Is.LessThan(0.02f), "the boots stay on the skis");
            // each pole aims down toward the snow beside the boots
            foreach (var grip in new[] { view.Rig.poleL, view.Rig.poleR })
                Assert.That(Vector3.Dot(grip.rotation * Vector3.down, Vector3.down), Is.GreaterThan(0.3f), $"{grip.name} points down");
            // skating on the flat: a crouch, no binding to open
            var flat = OnThePlane(0);
            flat.Discipline = Discipline.Ski;
            input.Skate = true;
            for (int i = 0; i < 60; i++) Step(flat, view, input);
            Assert.That(flat.Skating, Is.True, "the skier skates");
            Assert.That(view.FootGap, Is.LessThan(0.02f), "both boots stay on the skis skating");
            input.Skate = false;
            // a crash hangs each ski from its own boot
            r.Vx = 0; r.Vy = 20;
            r.Crash(1.3);
            for (int i = 0; i < 40; i++) Step(r, view, input);
            Assume.That(view.Tumble.active, "tumbling");
            var rig = view.Rig;
            Assert.That(rig.ankleL.position, Is.EqualTo(rig[B.LeftFoot].position).Using(new Vec3Within(0.01f)), "the left ski on its boot");
            Assert.That(rig.ankleR.position, Is.EqualTo(rig[B.RightFoot].position).Using(new Vec3Within(0.01f)), "the right ski on its boot");
        }

        /// <summary>
        /// the view's ground with a hole in it: no height (NaN) inside `hole` m of the origin, the 2 degree plane round
        /// it
        /// </summary>
        sealed class Holed : IGround
        {
            readonly PlaneGround plane = new PlaneGround(2);
            public double hole;
            public double groundHeight(double x, double y, double z = double.NaN) =>
                Math.Abs(x) < hole && Math.Abs(y) < hole ? double.NaN : plane.groundHeight(x, y);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => plane.groundNormal(x, y, o);
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        /// <summary>
        /// skating on a 2 degree plane for `n` frames, the boot on `ground`: the plants, the back boot's furthest off
        /// its binding, and whether it pushed
        /// </summary>
        (List<Plant> plants, float out_, RiderView view, Rider r, bool pushed) Skate(IGround ground, int n, bool withGround = true)
        {
            var r = OnThePlane(2);
            var view = View();
            var plants = new List<Plant>();
            if (withGround) view.Ground = ground;
            view.OnPlant = plants.Add;
            var input = new Sim.Input { Skate = true };
            float most = 0;
            bool pushed = false;
            for (int i = 0; i < n; i++)
            {
                Step(r, view, input);
                pushed |= r.Skating;
                // the right boot is the back one riding regular
                most = Mathf.Max(most, Vector3.Distance(view.Rig[B.RightFoot].position, view.Rig.ankleR.position));
            }
            return (plants, most, view, r, pushed);
        }

        [Test]
        public void SkatingTheBackBootLeavesItsBindingAndPrintsEachPlant()
        {
            var ground = new PlaneGround(2);
            var (plants, out_, view, r, pushed) = Skate(ground, 150);
            TestContext.WriteLine($"{plants.Count} plants, back boot up to {out_:F2} m off its binding, {r.Speed:F1} m/s");
            Assert.That(pushed, Is.True, "pushing");
            Assert.That(out_, Is.GreaterThan(0.2f), "the back boot out on the snow beside the board");
            Assert.That(view.Rig[B.LeftFoot].position, Is.EqualTo(view.Rig.ankleL.position).Using(new Vec3Within(0.01f)),
                "the front boot stays in its binding");
            Assert.That(plants.Count, Is.InRange(2, (int)(150 * Dt / Tuning.SkatePeriod) + 2), "a print each time the boot comes down");
            foreach (var p in plants)
            {
                Assert.That(p.side, Is.EqualTo(1), "the back (right) boot");
                Assert.That(Math.Abs(p.x - r.X), Is.LessThan(1.5), "beside the board");
            }
            // the clip-in brings the boot back to its binding
            var input = new Sim.Input();
            for (int i = 0; i < 60; i++) Step(r, view, input);
            Assert.That(Vector3.Distance(view.Rig[B.RightFoot].position, view.Rig.ankleR.position), Is.LessThan(0.01f), "clipped back in");
        }

        [Test]
        public void SkatingWithNoGroundKeepsTheBootInItsBinding()
        {
            var (plants, out_, _, _, pushed) = Skate(new PlaneGround(2), 90, withGround: false);
            Assert.That(pushed, Is.True);
            Assert.That(plants, Is.Empty, "as TS with no pack");
            Assert.That(out_, Is.LessThan(0.01f));
        }

        [Test]
        public void SkatingOverAHoleInTheSnowKeepsTheBootAtTheBoardsHeight()
        {
            var ground = new Holed { hole = 0 };
            var (_, _, view, r, _) = Skate(ground, 60);
            ground.hole = 1e6; // the whole pack goes NaN under the boot
            var input = new Sim.Input { Skate = true };
            float most = 0, worstDy = 0;
            for (int i = 0; i < 40; i++)
            {
                Step(r, view, input);
                var foot = view.Rig[B.RightFoot].position;
                Assert.That(float.IsNaN(foot.x) || float.IsNaN(foot.y), Is.False, "no NaN in the pose");
                // a spot with no height leaves the leg unsolved and the gap NaN (which NUnit orders below every number)
                Assert.That(float.IsNaN(view.FootGap), Is.False, "the boot's spot has a height");
                Assert.That(view.FootGap, Is.LessThan(0.02f), "both boots reach their spots");
                most = Mathf.Max(most, Vector3.Distance(foot, view.Rig.ankleR.position));
                worstDy = Mathf.Max(worstDy, Mathf.Abs(foot.y - view.Rig.board.position.y));
            }
            Assert.That(r.SkateFoot, Is.GreaterThan(0.9), "still skating");
            Assert.That(most, Is.GreaterThan(0.2f), "the boot still out on the snow beside the board");
            Assert.That(worstDy, Is.LessThan(0.4f), "at the board's own snow height");
        }

        [Test]
        public void AColourThatDoesNotParseKeepsTheOneBefore()
        {
            var view = View();
            var mats = view.Rig.mats;
            view.SetOutfit("#123456", "#abcdef", "#000000", "#ffffff", "#ff0000");
            Assert.That((Color32)mats[(int)M.Jacket].GetColor("_BaseColor"), Is.EqualTo(new Color32(0x12, 0x34, 0x56, 255)));
            view.SetOutfit("not a colour", "", null, "#ffffff", "#00ff00");
            Color32 C(M m) => mats[(int)m].GetColor("_BaseColor");
            Assert.That(C(M.Jacket), Is.EqualTo(new Color32(0x12, 0x34, 0x56, 255)), "a bad jacket keeps its colour");
            Assert.That(C(M.Pants), Is.EqualTo(new Color32(0xab, 0xcd, 0xef, 255)), "an empty one too");
            Assert.That(C(M.Helmet), Is.EqualTo(new Color32(0, 0, 0, 255)), "a missing one too");
            Assert.That(mats[(int)M.Gloves].GetColor("_BaseColor"), Is.EqualTo(Color.green), "the good ones change");
        }

        sealed class Vec3Within : IEqualityComparer<Vector3>
        {
            readonly float tol;
            public Vec3Within(float tol) { this.tol = tol; }
            public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < tol;
            public int GetHashCode(Vector3 v) => 0;
        }
    }
}
