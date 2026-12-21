using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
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
