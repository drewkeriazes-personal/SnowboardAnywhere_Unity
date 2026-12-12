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
            return new RiderView(root.transform);
        }

        /// <summary>a rider on the groomed plane, heading down its fall line (north) on the snow at `v` m/s, following it</summary>
        static Rider OnThePlane(double v)
        {
            var ground = new PlaneGround(Deg);
            var r = new Rider(ground, null);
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
                return $"{speed:F1} m/s, lean {lean:F0} deg, hard {hard:F2}, hips {hips:F2} m along the body ({hipsSnow:F2} m above the snow), " +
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
            Vector3 fl = rig[B.LeftFoot].position, fr = rig[B.RightFoot].position;
            foreach (var m in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!m.enabled || !m.gameObject.activeInHierarchy) continue;
                m.BakeMesh(baked, true);
                var verts = baked.vertices;
                var weights = m.sharedMesh.boneWeights;
                var bones = m.bones;
                var toWorld = m.transform.localToWorldMatrix;
                for (int k = 0; k < verts.Length; k++)
                {
                    // Unity sorts a vertex's weights, so boneIndex0 is its heaviest bone
                    if (!boneOf.TryGetValue(bones[weights[k].boneIndex0], out var bone)) continue;
                    string p = Part(bone);
                    if (p == null || p == "boots") continue;
                    var w = toWorld.MultiplyPoint3x4(verts[k]);
                    if (p == "hands") { o.hand = Mathf.Min(o.hand, view.Group.InverseTransformPoint(w).y); continue; }
                    // the lower shin sits in the boot
                    if (p == "shins" && Mathf.Min(Vector3.Distance(w, fl), Vector3.Distance(w, fr)) < 0.18f) continue;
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
                    if (o.Worst < Clear) fails.Add($"{side} {v} m/s: no knee, shin or thigh through the deck ({o.Worst * 100:F1} cm clear)");
                    if (!(Mathf.Abs(o.lean) >= 60 && o.hard > 0.9)) fails.Add($"{side} {v} m/s: laid over toward the snow (60 deg or more): {o.lean:F0} deg, hard {o.hard:F2}");
                    if (!(o.hips >= 0.45f)) fails.Add($"{side} {v} m/s: a long line, not folded onto the board (hips at least 0.45 m up the body line): {o.hips:F2} m");
                }
            TestContext.WriteLine($"plain full carve toeside 12 m/s: {Run(12, 1, -1, 0.75, 0.3)}");
            var squat = Run(8, 0, 0, 1.2, 0.3);
            TestContext.WriteLine($"straight squat 8 m/s: {squat}");
            float least = Mathf.Min(hips.ToArray());
            if (!(squat.hips < least - 0.08f && squat.hard == 0))
                fails.Add($"a straight squat still squats (hips well below a hard carve, no hard carve): {squat.hips:F2} m vs {least:F2} m, hard {squat.hard}");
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

        [Test]
        public void LeadChain()
        {
            var r = OnThePlane(0);
            var view = View();
            var input = new Sim.Input();
            for (int i = 0; i < 60; i++) Step(r, view, input);
            input.Tuck = true;
            for (int i = 0; i < 600 && r.Speed <= 12; i++) Step(r, view, input);
            input.Tuck = false;
            Assert.Greater(r.Speed, 12, "sped up straight");
            input.Steer = -1;
            for (int i = 0; i < 45; i++) Step(r, view, input);

            float rollPast = 0, yawErrMax = 0;
            int frames = 0;
            var fails = new List<string>();
            for (int t = 0; t < 4; t++)
            {
                int sign = t % 2 == 0 ? 1 : -1; // steer right rolls onto the toe (+) edge
                input.Steer = sign;
                var cross = new int?[Cross.Length];
                for (int i = 0; i < 50; i++)
                {
                    Step(r, view, input);
                    var s = Sample(r, view);
                    for (int k = 0; k < Cross.Length; k++) if (cross[k] == null && Of(s, k) * sign > 0.02f) cross[k] = (int)Math.Round(i * 1000 / 60.0);
                    frames++;
                    if (s.board * s.phys > 0 && Mathf.Abs(s.board) > Mathf.Abs(s.phys) + 1e-6f) rollPast = Mathf.Max(rollPast, Mathf.Abs(s.board) - Mathf.Abs(s.phys));
                    TestContext.WriteLine($"DIAG t{t} i{i} ground {r.OnGround} crash {r.Crashed:F2} v {r.Speed:F1} hard {r.HardCarve:F2} brake {r.BrakeAmt:F2} edge {r.Edge:F3} phys {s.phys:F3} board {s.board:F3} lean {s.lean:F3} up {s.upper:F2} hips {s.hips:F2}");
                    yawErrMax = Mathf.Max(yawErrMax, Mathf.Abs(s.yawErr));
                }
                string ms = string.Join(", ", Array.ConvertAll(Cross, k => $"{k} {cross[Array.IndexOf(Cross, k)]?.ToString() ?? "never"}"));
                TestContext.WriteLine($"switch {t + 1} ({(sign > 0 ? "right" : "left")}) crossing ms: {ms}, speed {r.Speed:F1}");
                bool all = Array.TrueForAll(cross, c => c != null);
                if (!all || !(cross[0] <= cross[1] && cross[1] <= cross[2] && cross[2] <= cross[3] && cross[3] <= cross[4]))
                    fails.Add($"switch {t + 1}: every link crosses to the new edge in order (shoulders, hips, body, physics, board): {ms}");
                else if (!(cross[4] - cross[0] >= 40 && cross[4] - cross[1] >= 20))
                    fails.Add($"switch {t + 1}: shoulders at least 40 ms and hips at least 20 ms ahead of the board: {ms}");
            }
            if (!(rollPast < 1e-3f)) fails.Add($"the drawn board never rolls past the physics edge on the engaged side: {rollPast * Mathf.Rad2Deg:F2} deg over");
            if (!(yawErrMax < 15 * Mathf.Deg2Rad)) fails.Add($"the drawn yaw stays within 15 deg of the physics yaw: max {yawErrMax * Mathf.Rad2Deg:F1} deg over {frames} frames");
            TestContext.WriteLine($"board over the physics edge {rollPast * Mathf.Rad2Deg:F3} deg, drawn yaw off by {yawErrMax * Mathf.Rad2Deg:F1} deg at most");

            // tap left and right every 8 frames for 22 taps: the worst frame-to-frame change of velocity of each body signal
            var names = new[] { "lean", "board", "yaw", "torsoY", "torsoZ", "hipsZ" };
            var jit = new List<float[]>();
            for (int t = 0; t < 22; t++)
            {
                input.Steer = t % 2 == 1 ? 1 : -1;
                for (int i = 0; i < 8; i++)
                {
                    Step(r, view, input);
                    var p = view.BlendedPose;
                    TestContext.WriteLine($"DIAGJ t{t} i{i} ground {r.OnGround} crash {r.Crashed:F2} v {r.Speed:F1} edge {r.Edge:F3} latG {r.LateralG:F2} lean {view.LeanAngle:F3} board {view.BoardRollDrawn:F3}");
                    jit.Add(new[] { view.LeanAngle, view.BoardRollDrawn, view.YawLead, p.torso.y, p.torso.z, p.hipsRot.z });
                }
            }
            var kink = new float[names.Length];
            for (int i = 2; i < jit.Count; i++)
                for (int k = 0; k < names.Length; k++) kink[k] = Mathf.Max(kink[k], Mathf.Abs(jit[i][k] - 2 * jit[i - 1][k] + jit[i - 2][k]));
            string kinks = string.Join(", ", Array.ConvertAll(names, k => $"{k} {kink[Array.IndexOf(names, k)]:F4}"));
            TestContext.WriteLine($"jitter (worst change of velocity per frame): {kinks}");
            // a critically damped follow of a 1 rad step with a 50 ms lag peaks near 0.03 rad/frame^2 at 60 Hz
            if (!(Mathf.Max(kink) < 0.04f)) fails.Add($"tapping left and right keeps the body smooth (no velocity kinks): {kinks}");
            view.Destroy();
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
