using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Tests
{
    /// <summary>
    /// The see-through scene (port of game/tools/treefadecheck.mjs): a chase camera behind a rider at 8 m/s on flat ground,
    /// TreeFade driving the globals and the trees' own fade function (Trees/Shaders/TreeFade.hlsl, read back through
    /// TreeFadeProbe.compute) deciding each tree. TS counted changed pixels in a box round the tree because it could not
    /// read its shader; this reads the crown's fade itself, 0 solid to 1 gone. The framing matters: a camera lower and
    /// farther back than the game's puts the trunk across the run on screen at a depth behind it, and nothing fades.
    /// </summary>
    public sealed class SeeThroughSceneTests
    {
        const string Probe = "Assets/Game/Camera/Editor/TreeFadeProbe.compute";
        const float DT = 1 / 60f;
        const double Ground = 100, Speed = 8, TreeH = 15, Crown = 2;
        /// <summary>solid: no more than this of the crown dithered out; see-through: at least this much</summary>
        const float Solid = 0.02f, SeeThrough = 0.3f;

        GameObject go;
        Camera cam;
        TreeFade fade;
        double rx, ry, hx, hy = 1;

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("chase camera", typeof(Camera));
            cam = go.GetComponent<Camera>();
            cam.fieldOfView = 68; // the Chase framing's
            fade = new TreeFade();
            rx = ry = 0; hx = 0; hy = 1;
        }

        [TearDown]
        public void TearDown()
        {
            TreeFade.Off();
            UnityEngine.Object.DestroyImmediate(go);
        }

        static double Flat(double x, double y) => Ground;

        /// <summary>
        /// ride for <paramref name="seconds"/> along heading (hx, hy) with the camera where the Chase framing puts it
        /// (ChaseCamera.Views.cs: 4.5 m back, 4 m up, aimed at the snow 10 m ahead)
        /// </summary>
        void Ride(double seconds)
        {
            for (int i = 0; i < Math.Round(seconds / DT); i++)
            {
                rx += hx * Speed * DT; ry += hy * Speed * DT;
                cam.transform.position = WorldFrame.ToUnity(rx - hx * 4.5, ry - hy * 4.5, Ground + 4);
                cam.transform.LookAt(WorldFrame.ToUnity(rx + hx * 10, ry + hy * 10, Ground));
                fade.Update(cam, rx, ry, Ground, hx * Speed, hy * Speed, Flat, DT, true);
            }
        }

        /// <summary>a point <paramref name="along"/> m ahead of the rider and <paramref name="side"/> m to the right,
        /// in pack metres</summary>
        (double x, double y) At(double along, double side) => (rx + hx * along + hy * side, ry + hy * along - hx * side);

        /// <summary>the crown fade of trees at these pack points, from the shader's own function</summary>
        float[] Fades(params (double x, double y)[] trees)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(Probe);
            int n = trees.Length;
            var tb = new ComputeBuffer(n, 16);
            var cb = new ComputeBuffer(n, 4);
            var fb = new ComputeBuffer(n, 8);
            try
            {
                var t4 = new Vector4[n];
                var cr = new float[n];
                for (int i = 0; i < n; i++)
                {
                    var b = WorldFrame.ToUnity(trees[i].x, trees[i].y, Ground);
                    t4[i] = new Vector4(b.x, b.y, b.z, (float)TreeH);
                    cr[i] = (float)Crown;
                }
                tb.SetData(t4); cb.SetData(cr);
                int k = cs.FindKernel("Probe");
                cs.SetBuffer(k, "_Trees", tb); cs.SetBuffer(k, "_Crowns", cb); cs.SetBuffer(k, "_Fades", fb);
                cs.SetInt("_Count", n);
                cs.SetMatrix("_ProbeView", cam.worldToCameraMatrix);
                cs.SetVector("_TreeFadeRider", fade.rider); cs.SetVector("_TreeFadeNext", fade.next);
                cs.SetVector("_TreeFadeAhead", fade.ahead); cs.SetVector("_TreeFadeAheadSlow", fade.aheadSlow);
                cs.SetFloat("_TreeFadeK", fade.k);
                cs.Dispatch(k, (n + 63) / 64, 1, 1);
                var got = new Vector2[n];
                fb.GetData(got);
                var crown = Array.ConvertAll(got, g => g.x);
                TestContext.WriteLine($"crown fades {string.Join(", ", Array.ConvertAll(crown, f => f.ToString("F3")))}");
                return crown;
            }
            finally { tb.Release(); cb.Release(); fb.Release(); }
        }

        /// <summary>the share the trees' shader keeps of boughs: their tree's fade, m from the camera, their trunk's m on the level (a 2 m
        /// crown), and whether they are the trunk</summary>
        static float[] Kept(float k, params (float fade, float metres, float level, bool trunk)[] boughs)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(Probe);
            using var b = new ComputeBuffer(boughs.Length, 16);
            using var o = new ComputeBuffer(boughs.Length, 4);
            b.SetData(Array.ConvertAll(boughs, x => new Vector4(x.fade, x.metres, x.level, x.trunk ? 1 : 0)));
            int kernel = cs.FindKernel("Lens");
            cs.SetBuffer(kernel, "_Boughs", b); cs.SetBuffer(kernel, "_Kept", o);
            cs.SetInt("_Count", boughs.Length);
            cs.SetFloat("_TreeFadeK", k);
            cs.Dispatch(kernel, 1, 1, 1);
            var got = new float[boughs.Length];
            o.GetData(got);
            return got;
        }

        [Test]
        public void ABoughOnTheChaseLensIsGoneAndOneAtThreeMetresIsWhole()
        {
            var got = Kept(1, (0, 0.2f, 9, false), (0, 1.5f, 9, false), (0, 2.25f, 9, false), (0, 3, 9, false),
                (1, 9, 9, false), (1, 1, 9, false));
            Assert.That(got[0], Is.Zero);
            Assert.That(got[1], Is.Zero, "gone at 1.5 m");
            Assert.That(got[2], Is.InRange(0.3f, 0.7f), "on its way at 2.25 m");
            Assert.That(got[3], Is.EqualTo(1));
            Assert.That(got[4], Is.EqualTo(0.25f).Within(1e-5f), "a tree that hides the rider keeps a quarter past the lens");
            Assert.That(got[5], Is.Zero, "and nothing on it");
        }

        [Test]
        public void ACrownTheLensIsInGoesWholeButItsTrunkShows()
        {
            var got = Kept(1, (1, 4, 3, false), (1, 4, 3, true), (0, 4, 3, false));
            Assert.That(got[0], Is.Zero, "the crown");
            Assert.That(got[1], Is.EqualTo(0.25f).Within(1e-5f), "a tree there to hit is never gone");
            Assert.That(got[2], Is.EqualTo(1), "a crown that hides nothing");
        }

        [Test]
        public void InFirstPersonTheBoughsStayInTheFace() =>
            Assert.That(Kept(0, (0, 0.2f, 1, false), (0, 1.5f, 1, true)), Is.All.EqualTo(1));

        /// <summary>a chase still's fade: the run-in's look-ahead trails the rider's as the ride's does, and Off clears it</summary>
        [Test]
        public void AChaseStillFadesAsTheRideDoes()
        {
            var ground = new PlaneGround(0);
            var view = new EyePose { id = "v", x = 0, y = 0, h = 0, fov = 68, chase = Speed };
            fade.Arrive(cam, ground, view);
            Assert.That(fade.k, Is.EqualTo(1));
            Assert.That(Shader.GetGlobalFloat("_TreeFadeK"), Is.EqualTo(1));
            var at = WorldFrame.ToUnity(0, 0, ground.groundHeight(0, 0) + 1);
            Assert.That(Vector3.Distance(fade.rider, at), Is.LessThan(1e-3f), "the rider is at the spot");
            float ahead = Vector3.Distance(fade.ahead, at), slow = Vector3.Distance(fade.aheadSlow, at);
            Assert.That(ahead, Is.InRange(18 - 3.6f, 18 - 2.8f), "10 m and a second's ride, less 0.4 s of lag");
            Assert.That(slow, Is.LessThan(ahead - 4), "the slow point trails farther");
            TreeFade.Off();
            Assert.That(Shader.GetGlobalFloat("_TreeFadeK"), Is.Zero);
            Assert.Throws<ArgumentException>(() => fade.Arrive(cam, ground, new EyePose { id = "eye" }));
        }

        [Test]
        public void TheTreeAheadIsSolidAt30MAndSeeThroughAt12M()
        {
            Ride(2);
            Assert.That(Fades(At(30, 0))[0], Is.LessThanOrEqualTo(Solid), "30 m out, past the look-ahead, still solid");
            Assert.That(Fades(At(12, 0))[0], Is.GreaterThanOrEqualTo(SeeThrough), "12 m out on the line, see-through");
        }

        [Test]
        public void TheSameTree5MEitherSideStaysSolid()
        {
            Ride(2);
            var f = Fades(At(8, 5), At(8, -5));
            Assert.That(f[0], Is.LessThanOrEqualTo(Solid), "5 m right, open snow behind it");
            Assert.That(f[1], Is.LessThanOrEqualTo(Solid), "5 m left");
        }

        [Test]
        public void ACrownBetweenTheCameraAndTheRiderFades()
        {
            Ride(2);
            // the trunk 2 m behind the rider and 0.6 crown radii beside the line, so the crown hangs over it (TS BUG-080)
            Assert.That(Fades(At(-2, 0.6 * Crown))[0], Is.GreaterThanOrEqualTo(SeeThrough));
        }

        [Test]
        public void TheTreeInTheBoardsPathStaysSolid()
        {
            Ride(2);
            Assert.That(Fades(At(2, 0))[0], Is.LessThanOrEqualTo(Solid), "about to be hit: the rider must see it");
        }

        [Test]
        public void TheOldLineStaysFadedAQuarterSecondAfterATurn()
        {
            Ride(2);
            var tree = At(12, 0);
            Assert.That(Fades(tree)[0], Is.GreaterThanOrEqualTo(SeeThrough), "faded before the turn");
            double a = 35 * Math.PI / 180, nx = hx * Math.Cos(a) + hy * Math.Sin(a), ny = hy * Math.Cos(a) - hx * Math.Sin(a);
            (hx, hy) = (nx, ny);
            Ride(0.25);
            Assert.That(Fades(tree)[0], Is.GreaterThanOrEqualTo(SeeThrough), "the slow look-ahead keeps the old line faded");
        }
    }
}
