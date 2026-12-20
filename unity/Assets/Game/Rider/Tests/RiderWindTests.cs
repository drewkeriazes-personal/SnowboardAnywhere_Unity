using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The clothes' wind and the style pass: only the player's view writes the global, a ghost's view its own materials, the
    /// wind is the flap downwind of the sim's velocity for the rider's fit (none at rest, none from a NaN), and every pass
    /// that draws the rider is RiderSnow's own, so the shadow and the depth move with the cloth. RiderWindOffset itself runs
    /// on the GPU (RiderWindCheck.compute) at the high end Drew rode (20 cm of flap): never into the surface, never down
    /// toward the board, and one motion for pieces that meet. How it looks is on Drew's GPU.
    /// </summary>
    public sealed class RiderWindTests
    {
        static readonly int WindId = Shader.PropertyToID("_RiderWind");
        static readonly Vector4 Sentinel = new Vector4(7, 7, 7, 7);
        readonly List<RiderView> views = new List<RiderView>();
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() => Shader.SetGlobalVector(WindId, Sentinel);

        [TearDown]
        public void TearDown()
        {
            foreach (var v in views) v.Destroy();
            foreach (var o in made) Object.DestroyImmediate(o);
            views.Clear(); made.Clear();
            Shader.SetGlobalVector(WindId, Vector4.zero);
            RiderView.Flutter = WindTune.Default;
        }

        RiderView View(Material[] mats = null)
        {
            var root = new GameObject("wind check");
            made.Add(root);
            var v = mats == null ? new RiderView(root.transform) : new RiderView(root.transform, mats);
            views.Add(v);
            return v;
        }

        /// <summary>a rider on the flat moving at (vx, vy) pack m/s, drawn for a few frames</summary>
        static void Ride(RiderView view, double vx, double vy)
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vx = vx; r.Vy = vy; r.Vz = 0;
            for (int i = 0; i < 5; i++) view.Update(r, 1 / 60f, false, false);
        }

        /// <summary>the full flap (m) for a rider of this look at this speed</summary>
        static float Flap(RiderLook look, double speed) => (float)RiderView.Flutter.Flap(speed, look.Fit);

        [Test]
        public void PlayerWritesTheFlapDownwind()
        {
            var view = View();
            Ride(view, 12, 5);
            var w = Shader.GetGlobalVector(WindId);
            float flap = Flap(view.Rig.Look, 13);
            Assert.Greater(flap, 0);
            Assert.AreEqual(-12 / 13f * flap, w.x, 1e-5f, "pack x is Unity x, against the travel");
            Assert.AreEqual(0, w.y, 1e-5f);
            Assert.AreEqual(-5 / 13f * flap, w.z, 1e-5f, "pack y (north) is Unity z");
            Assert.Greater(w.w, 0, "the wave's phase");
        }

        [Test]
        public void TheKnobsReachTheShader()
        {
            var calm = View();
            Ride(calm, 10, 0);
            RiderView.Flutter = WindTune.Parse("amp=0.1,rate=2,baggy=1");
            var view = View();
            Ride(view, 10, 0);
            Assert.AreEqual(-0.1f, view.Wind.x, 1e-5f, "full at 10 m/s, x1 on any fit");
            Assert.AreEqual(calm.Wind.w * 2 / (float)WindTune.Default.Rate, view.Wind.w, 1e-5f, "the phase runs at the rate");
        }

        [Test]
        public void ALookChangeFlapsFromTheNextFrame()
        {
            var view = View();
            var tight = new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, TopFit.Shell, BottomFit.Slim);
            Ride(view, 9, 0);
            Assert.AreEqual(Flap(RiderLook.Default, 9), -view.Wind.x, 1e-6f, "the default rider is baggy");
            view.SetLook(tight);
            Ride(view, 9, 0);
            Assert.AreEqual(Flap(tight, 9), -view.Wind.x, 1e-6f, "a tight shell");
            Assert.Less(Flap(tight, 9), Flap(RiderLook.Default, 9), "a tight shell flaps less than baggy");
        }

        [Test]
        public void OnlyTheSnowRiderWritesTheGlobal()
        {
            var view = View(RiderRig.DefaultMaterials());
            Ride(view, 12, 0);
            Assert.AreEqual(Sentinel, Shader.GetGlobalVector(WindId), "a Lit rider (the baked people's, the menu ghosts') leaves it");
        }

        [Test]
        public void GhostTakesItsOwn()
        {
            var lit = RiderRig.DefaultMaterials();
            var mats = new Material[lit.Length];
            var body = Shader.Find("SnowboardAnywhere/GhostBody");
            for (int i = 0; i < lit.Length; i++) { mats[i] = new Material(body); Object.DestroyImmediate(lit[i]); }
            var view = View(mats);
            Ride(view, 0, 9);
            Assert.AreEqual(Sentinel, Shader.GetGlobalVector(WindId), "the player's global untouched");
            Assert.AreEqual(-Flap(view.Rig.Look, 9), view.Wind.z, 1e-6f, "the same flap as a player of its fit and speed");
            foreach (var m in mats) Assert.AreEqual(view.Wind, m.GetVector(WindId), m.name);
        }

        [Test]
        public void RestIsStill()
        {
            var view = View();
            Ride(view, 0, 0);
            Assert.AreEqual(Vector3.zero, (Vector3)Shader.GetGlobalVector(WindId), "no wind, so the shader moves nothing");
        }

        [Test]
        public void NaNIsCalm()
        {
            var view = View();
            Ride(view, double.NaN, 3);
            var w = view.Wind;
            Assert.IsTrue(float.IsFinite(w.x) && float.IsFinite(w.y) && float.IsFinite(w.z), w.ToString());
            Assert.AreEqual(Vector3.zero, (Vector3)w, "no flap from a NaN");
        }

        /// <summary>the high end Drew rode: amp 0.08 times baggy 2.5</summary>
        const float HighEnd = 0.2f;

        /// <summary>RiderWindOffset on the GPU for each (position, mask) and normal under `wind`</summary>
        static Vector3[] Offsets(Vector4 wind, Vector4[] at, Vector3[] normals)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Rider/Tests/RiderWindCheck.compute");
            Assert.IsNotNull(cs, "RiderWindCheck.compute");
            int n = at.Length;
            var b0 = new ComputeBuffer(n, 16); var b1 = new ComputeBuffer(n, 16); var bo = new ComputeBuffer(n, 16);
            var got = new Vector4[n];
            try
            {
                b0.SetData(at); b1.SetData(System.Array.ConvertAll(normals, v => (Vector4)v));
                int k = cs.FindKernel("Offset");
                cs.SetVector("_RiderWind", wind);
                cs.SetBuffer(k, "In0", b0); cs.SetBuffer(k, "In1", b1); cs.SetBuffer(k, "Out", bo);
                cs.Dispatch(k, (n + 63) / 64, 1, 1);
                bo.GetData(got);
            }
            finally { b0.Release(); b1.Release(); bo.Release(); }
            return System.Array.ConvertAll(got, v => (Vector3)v);
        }

        static Vector3 OnSphere(System.Random rnd)
        {
            while (true)
            {
                var v = new Vector3((float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1);
                if (v.sqrMagnitude > 0.01f && v.sqrMagnitude <= 1) return v.normalized;
            }
        }

        [Test]
        public void TheClothNeverGoesIntoTheBodyOrTheBoard()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            var rnd = new System.Random(756);
            const int n = 4096;
            int moved = 0;
            for (int round = 0; round < 8; round++)
            {
                var wind = (Vector4)(OnSphere(rnd) * HighEnd);
                wind.w = (float)rnd.NextDouble() * 100;
                var at = new Vector4[n];
                var normals = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    var p = OnSphere(rnd) * 0.9f;
                    at[i] = new Vector4(p.x, p.y + 1, p.z, (float)rnd.NextDouble());
                    normals[i] = OnSphere(rnd);
                }
                var off = Offsets(wind, at, normals);
                for (int i = 0; i < n; i++)
                {
                    float reach = 1.5f * HighEnd * at[i].w;
                    Assert.GreaterOrEqual(Vector3.Dot(off[i], normals[i]), -1e-4f,
                        $"into the surface: {off[i]} on {normals[i]}, wind {wind}");
                    Assert.GreaterOrEqual(off[i].y, -1e-4f, $"down toward the board: {off[i]}, wind {wind}");
                    Assert.LessOrEqual(off[i].magnitude, reach + 1e-4f, $"past the mask's reach {reach}");
                    if (off[i].magnitude > 0.25f * reach) moved++;
                }
            }
            Assert.Greater(moved, n * 8 / 5, "and still moves: a fifth of the points by a quarter of their reach");
        }

        [Test]
        public void PiecesThatMeetMoveAsOne()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            var rnd = new System.Random(611);
            var wind = new Vector4(-HighEnd, 0, 0, 3.7f);
            const int n = 1024;
            var at = new Vector4[n];
            var a = new Vector3[n];
            var b = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var p = OnSphere(rnd) * 0.5f;
                at[i] = new Vector4(p.x, p.y + 1.4f, p.z, 0.3f + 0.7f * (float)rnd.NextDouble());
                // a torso's and a sleeve's normal at one point of the shoulder, both off the wind's side and not facing down
                Vector3 N() { var v = OnSphere(rnd); v.x = -Mathf.Abs(v.x) - 0.05f; v.y = Mathf.Abs(v.y); return v.normalized; }
                a[i] = N(); b[i] = N();
            }
            var oa = Offsets(wind, at, a);
            var ob = Offsets(wind, at, b);
            for (int i = 0; i < n; i++)
                Assert.Less((oa[i] - ob[i]).magnitude, 1e-4f, $"two pieces at {at[i]} part: {oa[i]} on {a[i]}, {ob[i]} on {b[i]}");
        }

        [Test]
        public void TheLeeSideBillowsAndTheWindwardLiesFlat()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            var down = new Vector3(0, 0, -1); // downwind
            const int n = 256;
            var at = new Vector4[n];
            for (int i = 0; i < n; i++) at[i] = new Vector4(0.01f * i, 1.2f, 0.003f * i, 1);
            var wind = new Vector4(0, 0, -HighEnd, 1.3f);
            var lee = Offsets(wind, at, Enumerable.Repeat(down, n).ToArray());
            var windward = Offsets(wind, at, Enumerable.Repeat(-down, n).ToArray());
            Assert.AreEqual(0.75f * HighEnd, lee.Average(o => Vector3.Dot(o, down)), 0.25f * HighEnd, "the back streams downwind");
            Assert.Less(windward.Max(o => o.magnitude), 1e-4f, "the front lies on the body");
        }

        [TestCase("SnowboardAnywhere/RiderSnow", TestName = "RiderSnow compiles")]
        [TestCase("SnowboardAnywhere/GhostBody", TestName = "GhostBody compiles")]
        public void ShaderCompiles(string name)
        {
            var s = Shader.Find(name);
            Assert.IsNotNull(s, name);
            Assert.IsFalse(ShaderUtil.ShaderHasError(s), name);
            Assert.IsTrue(s.isSupported, name);
        }

        [Test]
        public void EveryPassIsOurs()
        {
            var sub = ShaderUtil.GetShaderData(Shader.Find("SnowboardAnywhere/RiderSnow")).GetSubshader(0);
            var names = new List<string>();
            for (int i = 0; i < sub.PassCount; i++)
            {
                var pass = sub.GetPass(i);
                names.Add(pass.Name);
                StringAssert.Contains("RiderWindOffset", pass.SourceCode, $"{pass.Name}: a pass borrowed from Lit draws the cloth unmoved");
            }
            CollectionAssert.AreEquivalent(new[] { "ForwardLit", "ShadowCaster", "DepthOnly", "DepthNormals" }, names);
        }

        /// <summary>FEAT-734: the style is round the PBR in the lit pass, which keeps the additional lights (the Fire ghost's)</summary>
        [Test]
        public void LitPassKeepsTheStyleAndTheOtherLights()
        {
            var sub = ShaderUtil.GetShaderData(Shader.Find("SnowboardAnywhere/RiderSnow")).GetSubshader(0);
            for (int i = 0; i < sub.PassCount; i++)
            {
                var pass = sub.GetPass(i);
                if (pass.Name != "ForwardLit") continue;
                foreach (var needed in new[] { "RiderStyleBefore", "RiderStyleAfter", "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP" })
                    StringAssert.Contains(needed, pass.SourceCode, needed);
                return;
            }
            Assert.Fail("no ForwardLit pass");
        }
    }
}
