using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The first person and helmet cameras on the posed rider, across free look's whole range and look behind: no
    /// triangle of the drawn body, board or poles in view is cut by the near plane (a cut mesh shows its inside, and its
    /// one-sided faces read as see-through), and looking down shows his own torso, never its inside
    /// (FirstPersonViewTests.LookDown.cs). The sim rides an exact 15 degree plane, or a flat one to push along; each frame
    /// poses the view at the render pose, then frames the camera on its eye, in the game's order.
    /// </summary>
    public sealed partial class FirstPersonViewTests
    {
        const float Dt = 1 / 60f;
        /// <summary>free look's mouse gain (rad per unit of look delta) in ChaseCamera; its clamps are yaw 2.1 and pitch 1 rad</summary>
        const float LookGain = 0.003f;
        /// <summary>the widest window the test frames for: 21:9</summary>
        const float Aspect = 21 / 9f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>the sim rider on the plane with the posed view's eye, as RideDriver is to the cameras</summary>
        sealed class Ride : ICameraTarget
        {
            readonly PlaneGround plane;
            public readonly Sim.Input Input = new Sim.Input();
            public readonly RiderView View;
            public Rider Rider { get; }
            public bool Tuck => Input.Tuck;
            public bool OnLift { get; }
            public bool LiftAirborne => OnLift;

            public Ride(RiderView view, Discipline discipline, bool goofy, Riding how)
            {
                View = view;
                OnLift = how == Riding.Seated;
                plane = new PlaneGround(how == Riding.Skate || OnLift ? 0 : 15);
                Rider = new Rider(plane, null) { Discipline = discipline, Goofy = goofy };
                Rider.Surface.Groomed = 1;
                Rider.Reset(0, 0, 0);
                if (how == Riding.Skate) Rider.SkateTune = SkateTune.Real;
                if (how == Riding.Walk) Assert.AreEqual("", Rider.ToggleBoard(), "the board comes off");
                if (OnLift) Rider.Z = 30;
            }

            public bool Eye(out Vector3 eye)
            {
                eye = View.Eye();
                return true;
            }

            public double GroundHeight(double x, double y) => plane.groundHeight(x, y);
            public double BumpAt(double x, double y) => 0;

            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                z = vz = weight = 0;
                return false;
            }
        }

        public enum Riding { Straight, ToeCarve, HeelCarve, Tuck, JumpCharge, Air, Grab, Press, Stopped, Skate, Walk, Seated }

        static readonly Riding[] AllRiding = (Riding[])Enum.GetValues(typeof(Riding));

        /// <summary>the riding input for a frame: Air and Grab charge on the snow and let go 30 frames in, jumping again and again</summary>
        static void Hold(Ride ride, Riding how, int frame)
        {
            var i = ride.Input;
            i.Steer = how == Riding.ToeCarve ? 1 : how == Riding.HeelCarve ? -1 : Math.Sin(frame * 0.02) * 0.3;
            i.Tuck = how == Riding.Tuck || how == Riding.Walk; // on foot it walks on
            i.Skate = how == Riding.Skate;
            i.Brake = how == Riding.Stopped;
            i.Squat = how == Riding.Press;
            i.Grab = how == Riding.Grab && !ride.Rider.OnGround;
            bool held = how == Riding.JumpCharge || ((how == Riding.Air || how == Riding.Grab) && ride.Rider.OnGround && frame % 40 < 30);
            i.JumpReleased = i.JumpHeld && !held;
            i.JumpHeld = held;
        }

        (Ride, CameraRig) Make(CameraMode mode, Discipline discipline, bool goofy, RiderModel model = RiderModel.Original,
            Riding how = Riding.Straight, FacePiece face = FacePiece.Bare)
        {
            var root = new GameObject("first person");
            made.Add(root);
            var view = new RiderView(root.transform);
            view.SetLook(new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, model: model, face: face));
            var ride = new Ride(view, discipline, goofy, how);
            var go = new GameObject("camera", typeof(Camera));
            made.Add(go);
            var cam = go.GetComponent<Camera>();
            cam.aspect = Aspect;
            // the speed FOV opens first person widest (to 100 degrees tucked), so the most of the body is in view
            var rig = new CameraRig(cam, ride) { mode = mode, speedFov = true };
            rig.Snap();
            return (ride, rig);
        }

        /// <summary>one game frame: the sim, the body posed at the render pose for this camera, then the camera on its eye</summary>
        static void Frame(Ride ride, CameraRig rig, in CameraInput look)
        {
            var r = ride.Rider;
            if (!ride.OnLift) r.Update(Dt, ride.Input); // the chair carries him
            ride.View.FirstPerson = rig.FirstPerson;
            ride.View.HelmetCam = rig.mode == CameraMode.helmet;
            r.ApplyRenderPose();
            try { ride.View.Update(r, Dt, ride.Input.Tuck, ride.Input.Grab, ride.OnLift); }
            finally { r.RestoreSimPose(); }
            rig.Frame(Dt, look);
        }

        /// <summary>
        /// The nearest view depth of any drawn triangle inside the view's sides (each triangle clipped to the four side
        /// planes, which all pass through the eye), and where: a depth under the near plane is a cut.
        /// </summary>
        static (float depth, string what) Nearest(RiderView view, Camera cam)
        {
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * cam.aspect;
            var sides = new[] { new Vector3(1, 0, tanH), new Vector3(-1, 0, tanH), new Vector3(0, 1, tanV), new Vector3(0, -1, tanV) };
            var toCam = cam.worldToCameraMatrix;
            float best = float.PositiveInfinity;
            string what = "";
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var poly = new List<Vector3>(9);
            var next = new List<Vector3>(9);
            var baked = new Mesh();
            try
            {
                foreach (var rend in view.Group.GetComponentsInChildren<Renderer>())
                {
                    if (!rend.enabled || !rend.gameObject.activeInHierarchy) continue;
                    if (rend.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                    if (rend.name == "body far") continue; // the LODGroup draws it far out only
                    Mesh mesh;
                    BoneWeight[] weights = null;
                    Transform[] bones = null;
                    if (rend is SkinnedMeshRenderer skin)
                    {
                        skin.BakeMesh(baked, true);
                        mesh = baked;
                        weights = skin.sharedMesh.boneWeights;
                        bones = skin.bones;
                    }
                    else if (rend.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) mesh = mf.sharedMesh;
                    else continue;
                    mesh.GetVertices(verts);
                    var m = toCam * rend.transform.localToWorldMatrix;
                    // camera space looks down -z: flip z so it is the view depth
                    for (int v = 0; v < verts.Count; v++)
                    {
                        var c = m.MultiplyPoint3x4(verts[v]);
                        verts[v] = new Vector3(c.x, c.y, -c.z);
                    }
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        mesh.GetTriangles(tris, s);
                        for (int t = 0; t < tris.Count; t += 3)
                        {
                            poly.Clear();
                            poly.Add(verts[tris[t]]); poly.Add(verts[tris[t + 1]]); poly.Add(verts[tris[t + 2]]);
                            if (Mathf.Min(poly[0].z, Mathf.Min(poly[1].z, poly[2].z)) >= best) continue;
                            foreach (var side in sides)
                            {
                                Clip(poly, side, next);
                                (poly, next) = (next, poly);
                                if (poly.Count == 0) break;
                            }
                            foreach (var q in poly)
                            {
                                if (q.z >= best) continue;
                                best = q.z;
                                string bone = weights != null ? bones[weights[tris[t]].boneIndex0].name : rend.name;
                                what = $"{rend.name} near {bone}";
                            }
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(baked); }
            return (best, what);
        }

        /// <summary>the part of a convex polygon inside the plane through the eye side.x * x + side.y * y &lt;= side.z * depth</summary>
        static void Clip(List<Vector3> poly, Vector3 side, List<Vector3> into)
        {
            into.Clear();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 a = poly[i], b = poly[(i + 1) % poly.Count];
                float da = side.x * a.x + side.y * a.y - side.z * a.z, db = side.x * b.x + side.y * b.y - side.z * b.z;
                if (da <= 0) into.Add(a);
                if ((da < 0 && db > 0) || (da > 0 && db < 0)) into.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
        }

        /// <summary>
        /// Settle into the riding, then sweep free look over its range (pitch rows, yaw across each) and hold look behind,
        /// checking the near cut every frame.
        /// </summary>
        void Sweep(CameraMode mode, Discipline discipline, bool goofy, Riding how,
            RiderModel model = RiderModel.Original)
        {
            var (ride, rig) = Make(mode, discipline, goofy, model, how);
            int frame = 0, air = 0;
            float worst = float.PositiveInfinity, near = 0;
            string at = "";
            void Step(in CameraInput look, string label)
            {
                Hold(ride, how, frame++);
                Frame(ride, rig, look);
                if (!ride.Rider.OnGround) air++;
                var (d, what) = Nearest(ride.View, rig.camera);
                float margin = d - rig.camera.nearClipPlane;
                if (margin < worst) { worst = margin; near = d; at = $"{label}, {what}"; }
            }
            for (int i = 0; i < 90; i++) Step(default, "settling");
            // free look's pitch rows (its clamp is 1 rad up and down), each swept from full left to full right
            for (float pitch = -1; pitch <= 1.01f; pitch += 0.2f)
            {
                Step(new CameraInput { looking = true, lookDx = -1e4f, lookDy = 1e4f }, "reset");
                Step(new CameraInput { looking = true, lookDy = -(pitch + 1) / LookGain }, "row");
                for (float yaw = -2.1f; yaw <= 2.1f; yaw += 0.15f)
                    Step(new CameraInput { looking = true, lookDx = 0.15f / LookGain }, $"looking pitch {pitch:F1} yaw {yaw:F2}");
            }
            for (int i = 0; i < 60; i++) { rig.glance = true; Step(new CameraInput { glance = true }, "looking behind"); }
            TestContext.WriteLine($"{mode} {model} {discipline}{(goofy ? " goofy" : "")} {how}: nearest drawn triangle {near * 100:F1} cm " +
                $"(near plane {rig.camera.nearClipPlane * 100:F1} cm) at {at}; {air} of {frame} frames in the air");
            Assert.GreaterOrEqual(worst, 0f, $"{mode} {how}: a drawn triangle {near * 100:F1} cm from the eye is cut by the near " +
                $"plane at {rig.camera.nearClipPlane * 100:F1} cm ({at})");
        }

        [Test]
        public void FirstPersonNeverCutsTheBody([ValueSource(nameof(AllRiding))] Riding how) =>
            Sweep(CameraMode.fp, Discipline.Board, false, how);

        [Test]
        public void HelmetCamNeverCutsTheBody([ValueSource(nameof(AllRiding))] Riding how) =>
            Sweep(CameraMode.helmet, Discipline.Board, false, how);

        [Test]
        public void TheModelledRiderIsNeverCutEither([ValueSource(nameof(AllRiding))] Riding how) =>
            Sweep(CameraMode.fp, Discipline.Board, false, how, RiderModel.V4);

        [TestCase(Discipline.Board, true)]
        [TestCase(Discipline.Ski, false)]
        public void GoofyAndSkisNeverCutTheBody(Discipline discipline, bool goofy)
        {
            foreach (var how in new[] { Riding.Straight, Riding.ToeCarve, Riding.HeelCarve, Riding.Tuck })
                Sweep(CameraMode.fp, discipline, goofy, how);
        }

        [Test]
        public void FirstPersonHidesTheHeadAndTheHelmetCamTheTorsoToo()
        {
            var (ride, rig) = Make(CameraMode.fp, Discipline.Board, false);
            var view = ride.View;
            void Expect(ShadowCastingMode head, ShadowCastingMode torso, string when)
            {
                Assert.AreEqual(head, view.Rig.head.shadowCastingMode, $"the head {when}");
                Assert.AreEqual(torso, view.Rig.core.shadowCastingMode, $"the torso {when}");
                Assert.IsTrue(view.Rig.head.enabled && view.Rig.core.enabled, $"both still cast their shadow {when}");
            }
            for (int i = 0; i < 5; i++) Frame(ride, rig, default);
            Expect(ShadowCastingMode.ShadowsOnly, ShadowCastingMode.On, "in first person");
            // a stance and a discipline change rebuild the rig
            ride.Rider.Goofy = true;
            Frame(ride, rig, default);
            Expect(ShadowCastingMode.ShadowsOnly, ShadowCastingMode.On, "after goofy rebuilds the rig");
            ride.Rider.Discipline = Discipline.Ski;
            Frame(ride, rig, default);
            Expect(ShadowCastingMode.ShadowsOnly, ShadowCastingMode.On, "after skis rebuild the rig");
            rig.mode = CameraMode.chase;
            Frame(ride, rig, default);
            Expect(ShadowCastingMode.On, ShadowCastingMode.On, "in the chase camera");
            rig.mode = CameraMode.fp;
            Frame(ride, rig, default);
            rig.mode = CameraMode.helmet;
            Frame(ride, rig, default);
            Expect(ShadowCastingMode.ShadowsOnly, ShadowCastingMode.ShadowsOnly, "straight from first person to the helmet cam");
            rig.mode = CameraMode.fp;
            Frame(ride, rig, default);
            Expect(ShadowCastingMode.ShadowsOnly, ShadowCastingMode.On, "and back");
        }

        /// <summary>a crash throws the eye about the chest: the torso is hidden from the fall until he lets go of the tumble</summary>
        [Test]
        public void ACrashHidesTheTorsoUntilHeIsUp()
        {
            var (ride, rig) = Make(CameraMode.fp, Discipline.Board, false);
            var view = ride.View;
            view.Tumble.random = new System.Random(3).NextDouble;
            for (int i = 0; i < 60; i++) Frame(ride, rig, default);
            ride.Rider.Crash(1.3);
            int tumbled = 0;
            for (int i = 0; i < 900 && (tumbled == 0 || view.Tumble.active || ride.Rider.Crashed > 0); i++)
            {
                Frame(ride, rig, default);
                if (view.Tumble.active) tumbled++;
                Assert.AreEqual(view.Tumble.active ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On, view.Rig.core.shadowCastingMode,
                    $"frame {i}, tumbling {view.Tumble.active}");
            }
            Assert.Greater(tumbled, 10, "the ragdoll ran");
            Assert.False(view.Tumble.active, "and he is up");
        }

        /// <summary>
        /// The one-pass close near plane needs the depth buffer TS lacked: 32-bit float with reversed Z, which holds 0.05 m to
        /// 300 km. URP's camera depth target is the renderer's attachment format, the platform default unless set.
        /// </summary>
        [Test]
        public void TheDepthBufferHoldsTheCloseNearPlane()
        {
            Assert.IsTrue(SystemInfo.usesReversedZBuffer, "reversed Z");
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            Assert.AreEqual(DepthFormat.Default, renderer.depthAttachmentFormat, "the platform's default depth target");
            Assert.AreEqual(GraphicsFormat.D32_SFloat_S8_UInt, CoreUtils.GetDefaultDepthStencilFormat(), "which is 32-bit float");
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset").supportsHDR,
                "HDR on, so the camera draws to URP's own target with that depth");
        }
    }
}
