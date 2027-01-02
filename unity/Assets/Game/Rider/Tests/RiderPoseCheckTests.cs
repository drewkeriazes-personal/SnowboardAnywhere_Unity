using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The rider pose numbers of TS hardposecheck.mjs (the hard carve's skin clearance over the deck, its lean and its long
    /// body line, a squat that still squats) and leadcheck.mjs (the lead chain's order at each edge change, the board never
    /// drawn past the physics edge, no kinks when tapping, the drawn yaw near the physics yaw), with their labels and limits.
    /// The sim rider rides an exact 15 degree groomed plane and the view poses every frame at the render pose, as the TS
    /// checks step the game. leancheck.mjs has no pass or fail (it prints and saves shots), so its numbers are these.
    /// </summary>
    public sealed class RiderPoseCheckTests
    {
        const double Dt = 1 / 60.0;
        const double Deg = 15;
        /// <summary>about 5 cm of skin between the knees, shins and thighs and the deck (hardposecheck's CLEAR)</summary>
        const float Clear = 0.05f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View()
        {
            var root = new GameObject("pose check");
            made.Add(root);
            var view = new RiderView(root.transform);
            view.SetLook(RiderLook.Default.WithModel(RiderModel.Original)); // the clearances are of its tubes, TS's
            return view;
        }

        /// <summary>a rider on the groomed plane, heading down its fall line (north) on the snow at `v` m/s, following it</summary>
        static Rider OnThePlane(double v, SnowTriggers triggers = SnowTriggers.Classic)
        {
            var ground = new PlaneGround(Deg);
            var r = new Rider(ground, null) { SnowTriggers = triggers };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = v; r.Vx = 0;
            r.Z = ground.groundHeight(r.X, r.Y);
            r.Vz = -Math.Tan(Deg * Math.PI / 180) * v;
            return r;
        }

        static void Step(Rider r, RiderView view, Sim.Input input)
        {
            r.Update(Dt, input);
            r.ApplyRenderPose();
            view.Update(r, (float)Dt, false, false);
            r.RestoreSimPose();
        }

        sealed class PoseRun
        {
            public readonly Dictionary<string, float> deck = new Dictionary<string, float>();
            public float lean, hips = float.PositiveInfinity, hipsSnow = float.PositiveInfinity, hand = float.PositiveInfinity;
            public double hard, speed;
            public bool crashed;

            public float Worst => Math.Min(Get("shins"), Math.Min(Get("thighs"), Get("seat")));
            float Get(string p) => deck.TryGetValue(p, out var v) ? v : 1;

            public override string ToString()
            {
                var parts = new List<string>();
                foreach (var kv in deck) parts.Add($"{kv.Key} {kv.Value * 100:F1} cm");
                return $"{speed:F1} m/s, lean {lean:F0} deg, hard {hard:F2}, hips {hips:F2} m along the body ({hipsSnow:F2} m " +
                    $"above the snow), " +
                    $"inside hand {hand:F2} m, deck clearance {string.Join(", ", parts)}{(crashed ? " CRASHED" : "")}";
            }
        }

        /// <summary>which body part a vertex is skinned to (hardposecheck's part): null for the spine, head and upper arms</summary>
        static string Part(B b)
        {
            switch (b)
            {
                case B.LeftFoot: case B.RightFoot: return "boots";
                case B.LeftLeg: case B.RightLeg: return "shins";
                case B.LeftUpLeg: case B.RightUpLeg: return "thighs";
                case B.Hips: return "seat";
                case B.LeftHand: case B.RightHand: case B.LeftForeArm: case B.RightForeArm: return "hands";
                default: return null;
            }
        }

        /// <summary>every skinned vertex as posed this frame, measured over the deck in the board's frame (hardposecheck's run)</summary>
        static void Measure(RiderView view, PoseRun o, Mesh baked)
        {
            var rig = view.Rig;
            var boneOf = new Dictionary<Transform, B>();
            foreach (B b in Enum.GetValues(typeof(B))) boneOf[rig[b]] = b;
            foreach (var m in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!m.enabled || !m.gameObject.activeInHierarchy) continue;
                m.BakeMesh(baked, true);
                var verts = baked.vertices;
                var weights = m.sharedMesh.boneWeights;
                var bones = m.bones;
                var toWorld = m.transform.localToWorldMatrix;
                var rest = m.sharedMesh.vertices;
                int foot = Array.IndexOf(bones, rig[B.LeftFoot]);
                float ankleY = foot < 0 ? float.NegativeInfinity : m.sharedMesh.bindposes[foot].inverse.GetColumn(3).y;
                for (int k = 0; k < verts.Length; k++)
                {
                    // Unity sorts a vertex's weights, so boneIndex0 is its heaviest bone
                    if (!boneOf.TryGetValue(bones[weights[k].boneIndex0], out var bone)) continue;
                    string p = Part(bone);
                    if (p == null || p == "boots") continue;
                    var w = toWorld.MultiplyPoint3x4(verts[k]);
                    if (p == "hands") { o.hand = Mathf.Min(o.hand, view.Group.InverseTransformPoint(w).y); continue; }
                    // the lower shin sits in the boot: hardposecheck skips shin vertices within 0.18 m of an ankle, which on TS's
                    // shell legs is every ring up to 0.16 m above it; by bind height, so a fatter fit's same rings are skipped
                    // too rather than counted once their radius carries them past 0.18 m
                    if (p == "shins" && rest[k].y - ankleY < 0.18f) continue;
                    var b = rig.board.InverseTransformPoint(w); // deck top at y = 0.022, half width 0.13
                    if (Mathf.Abs(b.x) > 0.15f || Mathf.Abs(b.z) > 0.75f) continue;
                    float c = b.y - 0.022f;
                    if (!o.deck.TryGetValue(p, out var was) || c < was) o.deck[p] = c;
                }
            }
        }

        /// <summary>
        /// hardposecheck's run: `v` m/s down the fall line, steer `steer`, the squat key from `pressAt` s (never if under 0),
        /// for `T` s, measured over the last `measure` s (in a hard carve only, when pressing into one)
        /// </summary>
        PoseRun Run(double v, double steer, double pressAt, double T, double measure)
        {
            var r = OnThePlane(v);
            var view = View();
            var input = new Sim.Input();
            var o = new PoseRun();
            var baked = new Mesh();
            made.Add(baked);
            int n = (int)Math.Round(T / Dt), from = n - (int)Math.Round(measure / Dt);
            for (int i = 0; i < n; i++)
            {
                double t = i * Dt;
                input.Steer = steer; input.Squat = pressAt >= 0 && t >= pressAt;
                Step(r, view, input);
                if (i < from || r.Crashed > 0 || (pressAt >= 0 && steer != 0 && r.HardCarve < 0.5)) continue;
                Measure(view, o, baked);
                o.hips = Mathf.Min(o.hips, view.Rig[B.Hips].localPosition.y);
                o.hipsSnow = Mathf.Min(o.hipsSnow, view.Group.InverseTransformPoint(view.Rig[B.Hips].position).y);
                if (Mathf.Abs(view.LeanAngle) > Mathf.Abs(o.lean)) o.lean = view.LeanAngle;
                o.hard = Math.Max(o.hard, r.HardCarve);
                o.speed = r.Speed;
            }
            o.lean *= Mathf.Rad2Deg;
            o.crashed = r.Crashed > 0;
            view.Destroy();
            return o;
        }

        [Test]
        public void HardCarvePose()
        {
            var hips = new List<float>();
            var fails = new List<string>();
            foreach (double v in new[] { 12.0, 18.0 })
                foreach (var (side, steer) in new[] { ("toeside", 1.0), ("heelside", -1.0) })
                {
                    var o = Run(v, steer, 0.25, 0.6, 0.25);
                    TestContext.WriteLine($"hard carve {side} {v} m/s: {o}");
                    hips.Add(o.hips);
                    string at = $"{side} {v} m/s";
                    if (o.Worst < Clear) fails.Add($"{at}: no knee, shin or thigh through the deck ({o.Worst * 100:F1} cm clear)");
                    if (!(Mathf.Abs(o.lean) >= 60 && o.hard > 0.9))
                        fails.Add($"{at}: laid over toward the snow (60 deg or more): {o.lean:F0} deg, hard {o.hard:F2}");
                    if (!(o.hips >= 0.45f))
                        fails.Add($"{at}: a long line, not folded onto the board (hips at least 0.45 m up the body line): {o.hips:F2} m");
                }
            TestContext.WriteLine($"plain full carve toeside 12 m/s: {Run(12, 1, -1, 0.75, 0.3)}");
            var squat = Run(8, 0, 0, 1.2, 0.3);
            TestContext.WriteLine($"straight squat 8 m/s: {squat}");
            float least = Mathf.Min(hips.ToArray());
            if (!(squat.hips < least - 0.08f && squat.hard == 0))
                fails.Add("a straight squat still squats (hips well below a hard carve, no hard carve): " +
                    $"{squat.hips:F2} m vs {least:F2} m, hard {squat.hard}");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>one frame of the lead chain (TS leadState and the physics edge)</summary>
        struct LeadSample { public float upper, hips, lean, edge, board, phys, yawErr; }

        static LeadSample Sample(Rider r, RiderView v) => new LeadSample
        {
            upper = v.EdgeUpper, hips = v.EdgeHips, lean = v.LeanAngle, edge = (float)r.Edge, board = v.BoardRollDrawn, phys = v.PhysRoll,
            yawErr = Mathf.DeltaAngle(v.DrawnYaw * Mathf.Rad2Deg, (float)r.BoardYaw * Mathf.Rad2Deg) * Mathf.Deg2Rad,
        };

        static float Of(LeadSample s, int k) => k == 0 ? s.upper : k == 1 ? s.hips : k == 2 ? s.lean : k == 3 ? s.edge : s.board;
        static readonly string[] Cross = { "upper", "hips", "lean", "edge", "board" };

        /// <summary>what leadcheck measures over its ride: the crossing order at four edge changes, then tapping</summary>
        sealed class LeadRun
        {
            public readonly List<int?[]> crossings = new List<int?[]>();
            public readonly List<string> lines = new List<string>();
            public float rollPast, yawErrMax;
            public int frames;
            public readonly float[] kink = new float[KinkNames.Length];
        }

        static readonly string[] KinkNames = { "lean", "board", "yaw", "torsoY", "torsoZ", "hipsZ" };

        /// <summary>
        /// leadcheck's ride: speed up straight past 12 m/s in a tuck, hold the left edge, switch sides four times (50 frames
        /// each, the frame each link first crosses 0.02 onto the new side), then tap left and right every 8 frames 22 times
        /// </summary>
        LeadRun RideLeadCheck(SnowTriggers triggers, bool sways = true)
        {
            var r = OnThePlane(0, triggers);
            var view = View();
            if (!sways) view.SetLead(LeadTune.Default.WithSway(0));
            var input = new Sim.Input();
            var o = new LeadRun();
            for (int i = 0; i < 60; i++) Step(r, view, input);
            input.Tuck = true;
            for (int i = 0; i < 600 && r.Speed <= 12; i++) Step(r, view, input);
            input.Tuck = false;
            Assert.Greater(r.Speed, 12, "sped up straight");
            input.Steer = -1;
            for (int i = 0; i < 45; i++) Step(r, view, input);
            for (int t = 0; t < 4; t++)
            {
                int sign = t % 2 == 0 ? 1 : -1; // steer right rolls onto the toe (+) edge
                input.Steer = sign;
                var cross = new int?[Cross.Length];
                for (int i = 0; i < 50; i++)
                {
                    Step(r, view, input);
                    var s = Sample(r, view);
                    for (int k = 0; k < Cross.Length; k++)
                        if (cross[k] == null && Of(s, k) * sign > 0.02f) cross[k] = (int)Math.Round(i * 1000 / 60.0);
                    o.frames++;
                    if (s.board * s.phys > 0 && Mathf.Abs(s.board) > Mathf.Abs(s.phys) + 1e-6f)
                        o.rollPast = Mathf.Max(o.rollPast, Mathf.Abs(s.board) - Mathf.Abs(s.phys));
                    o.yawErrMax = Mathf.Max(o.yawErrMax, Mathf.Abs(s.yawErr));
                }
                o.crossings.Add(cross);
                o.lines.Add($"switch {t + 1} ({(sign > 0 ? "right" : "left")}) crossing ms: {Ms(cross)}, speed {r.Speed:F1}");
            }
            // the worst frame-to-frame change of velocity of each body signal (rad per frame^2)
            var jit = new List<float[]>();
            for (int t = 0; t < 22; t++)
            {
                input.Steer = t % 2 == 1 ? 1 : -1;
                for (int i = 0; i < 8; i++)
                {
                    Step(r, view, input);
                    var p = view.BlendedPose;
                    jit.Add(new[] { view.LeanAngle, view.BoardRollDrawn, view.YawLead, p.torso.y, p.torso.z, p.hipsRot.z });
                }
            }
            for (int i = 2; i < jit.Count; i++)
                for (int k = 0; k < KinkNames.Length; k++) o.kink[k] = Mathf.Max(o.kink[k],
                    Mathf.Abs(jit[i][k] - 2 * jit[i - 1][k] + jit[i - 2][k]));
            Assert.LessOrEqual(r.Crashed, 0, "he rode it all");
            view.Destroy();
            foreach (var l in o.lines) TestContext.WriteLine(l);
            TestContext.WriteLine($"board over the physics edge {o.rollPast * Mathf.Rad2Deg:F3} deg, drawn yaw off by " +
                $"{o.yawErrMax * Mathf.Rad2Deg:F1} deg at most");
            TestContext.WriteLine($"jitter (worst change of velocity per frame): {Kinks(o)}");
            return o;
        }

        static string Ms(int?[] cross) =>
            string.Join(", ", Array.ConvertAll(Cross, k => $"{k} {cross[Array.IndexOf(Cross, k)]?.ToString() ?? "never"}"));

        static string Kinks(LeadRun o) => string.Join(", ", Array.ConvertAll(KinkNames, k
            => $"{k} {o.kink[Array.IndexOf(KinkNames, k)]:F4}"));

        [Test]
        public void LeadChain([Values(SnowTriggers.Classic, SnowTriggers.Dig)] SnowTriggers triggers)
        {
            var o = RideLeadCheck(triggers, sways: false);
            var fails = new List<string>();
            for (int t = 0; t < o.crossings.Count; t++)
            {
                var c = o.crossings[t];
                // the drawn body is rate-limited so a fast rock sways (RiderView LEAN_RATE): the physics edge may cross
                // first, but what is drawn keeps the order shoulders, hips, body, board
                if (!Array.TrueForAll(c, x => x != null) || !(c[0] <= c[1] && c[1] <= c[2] && c[2] <= c[4]))
                    fails.Add($"switch {t + 1}: every drawn link crosses to the new edge in order (shoulders, hips, body, " +
                        $"board): {Ms(c)}");
                else if (!(c[4] - c[0] >= 40 && c[4] - c[1] >= 20))
                    fails.Add($"switch {t + 1}: shoulders at least 40 ms and hips at least 20 ms ahead of the board: {Ms(c)}");
            }
            if (!(o.yawErrMax < 15 * Mathf.Deg2Rad))
                fails.Add($"the drawn yaw stays within 15 deg of the physics yaw: max {o.yawErrMax * Mathf.Rad2Deg:F1} deg over " +
                    $"{o.frames} frames");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>
        /// Body sway: he steers with his ankles and knees, so the board is over first, then the body, and the chest last, by about as
        /// much to his toes as to his heels, with his boots in the bindings and his legs over the deck all the way
        /// </summary>
        [Test]
        public void TheBoardGoesFirstAndHisBodySwaysOverAfterIt([Values(0.3f, 0.8f, 1)] float time)
        {
            var r = OnThePlane(14, SnowTriggers.Dig);
            var view = View();
            view.SetLead(LeadTune.Default.WithSway(time));
            var input = new Sim.Input { Steer = -1 };
            for (int i = 0; i < 90; i++) Step(r, view, input);
            var fails = new List<string>();
            var chests = new List<float>();
            var baked = new Mesh();
            made.Add(baked);
            for (int t = 0; t < 4; t++)
            {
                int side = t % 2 == 0 ? 1 : -1;
                input.Steer = side;
                float board = -1, body = -1, chest = -1, gap = 0, furthest = float.NegativeInfinity, back = 0;
                var o = new PoseRun();
                for (int i = 0; i < 90; i++)
                {
                    Step(r, view, input);
                    var line = view.Group.InverseTransformVector(view.Rig[B.Spine2].position - view.Rig[B.Hips].position);
                    float at = i / 60f, over = Mathf.Atan2(line.x, line.y) * Mathf.Rad2Deg * side;
                    furthest = Mathf.Max(furthest, over);
                    back = Mathf.Max(back, furthest - over);
                    if (board < 0 && view.BoardRollDrawn * side > 0.02f) board = at;
                    if (body < 0 && view.LeanAngle * side > 0.02f) body = at;
                    if (chest < 0 && view.LeanAngle * side + view.Sway.Chest * side > 0.02f) chest = at;
                    gap = Mathf.Max(gap, view.FootGap);
                    if (i % 3 == 0) Measure(view, o, baked);
                    if (i % 6 == 0) TestContext.WriteLine($"  {at:F2} board {view.BoardRollDrawn * Mathf.Rad2Deg,4:F0} " +
                        $"body {view.LeanAngle * Mathf.Rad2Deg,4:F0} chest {view.Sway.Chest * Mathf.Rad2Deg,4:F0} " +
                        $"spine {over * side,4:F0}");
                }
                chests.Add(chest);
                string on = $"{time} s, switch {t + 1} ({(side > 0 ? "toes" : "heels")}): board {board:F2}, " +
                    $"body {body:F2}, chest {chest:F2} s, boots {gap * 100:F1} cm off, legs {o.Worst * 100:F1} cm over the deck, chest back {back:F0} deg";
                TestContext.WriteLine(on);
                if (!(board >= 0 && board <= body && body < chest)) fails.Add("board, body, chest in order: " + on);
                if (back > 8) fails.Add("his chest goes over once, not to and fro: " + on);
                if (gap > 0.01f) fails.Add("boots in the bindings: " + on);
                if (o.Worst < 0) fails.Add("no leg through the deck: " + on);
            }
            if (Mathf.Abs(chests[0] - chests[1]) > 0.1f) fails.Add($"as long to his toes as to his heels: {chests[0]:F2}, {chests[1]:F2} s");
            Assert.LessOrEqual(r.Crashed, 0, "he rode it all");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>quick turns from side to side and then the stick let go: the drawn rider stands up, and never swings out to a side first</summary>
        [Test]
        public void LetGoAfterQuickTurnsHeStandsStraightUp([Values(12, 18, 24)] int every, [Values(1, 2, 4, 5)] int turns)
        {
            var r = OnThePlane(14, SnowTriggers.Dig);
            var view = View();
            var input = new Sim.Input();
            for (int i = 0; i < 30; i++) Step(r, view, input);
            float Spine()
            {
                var line = view.Group.InverseTransformVector(view.Rig[B.Spine2].position - view.Rig[B.Hips].position);
                return Mathf.Atan2(line.x, line.y) * Mathf.Rad2Deg;
            }
            for (int t = 0; t < turns; t++)
            {
                input.Steer = t % 2 == 0 ? 1 : -1;
                for (int i = 0; i < every; i++) Step(r, view, input);
            }
            input.Steer = 0;
            var back = new List<float>();
            for (int i = 0; i < 120; i++) { Step(r, view, input); back.Add(Spine()); }
            // he settles a few degrees off plumb when the turns left him across the hill
            float stands = back[back.Count - 1], least = float.PositiveInfinity, further = 0;
            foreach (float at in back)
            {
                least = Mathf.Min(least, Mathf.Abs(at - stands));
                further = Mathf.Max(further, Mathf.Abs(at - stands) - least);
            }
            TestContext.WriteLine($"{turns} turns of {every} frames: his back {further:F1} deg back out");
            Assert.LessOrEqual(r.Crashed, 0, "he rode it all");
            Assert.Less(further, 8, "stands up without leaning out again (deg)");
        }

        // Classic's edge goes from still to full speed in one step, 0.17 rad per frame^2: the board can be on it or smooth, not both
        [TestCase(SnowTriggers.Dig)]
        [TestCase(SnowTriggers.Classic, Ignore = "#474: Classic, Arcade and skis keep TS's board, up to 4.3 deg over; Drew's call")]
        public void BoardNeverPastThePhysicsEdgeAndTapsStaySmooth(SnowTriggers triggers)
        {
            var o = RideLeadCheck(triggers);
            var fails = new List<string>();
            if (!(o.rollPast < 1e-3f))
                fails.Add($"the drawn board never rolls past the physics edge on the engaged side: " +
                    $"{o.rollPast * Mathf.Rad2Deg:F2} deg over");
            // a critically damped follow of a 1 rad step with a 50 ms lag peaks near 0.03 rad/frame^2 at 60 Hz
            if (!(Mathf.Max(o.kink) < 0.04f)) fails.Add($"tapping left and right keeps the body smooth (no velocity kinks): {Kinks(o)}");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [Test]
        public void TapsSwayTheBodyInEveryMode([Values(SnowTriggers.Classic, SnowTriggers.Dig)] SnowTriggers triggers)
        {
            var o = RideLeadCheck(triggers);
            Assert.Less(o.kink[Array.IndexOf(KinkNames, "lean")], 0.04f, $"no velocity kinks in the lean: {Kinks(o)}");
        }
    }
}
