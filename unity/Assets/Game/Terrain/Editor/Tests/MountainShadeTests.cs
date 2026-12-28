using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The mountains' shade as the shaders draw it (TerrainHorizon.hlsl's MountainSnow, in a compute shader), against the
    /// map the spray reads, on made-up ground: a ridge running north over a plain, the light low in the east.
    /// </summary>
    public sealed class MountainShadeTests
    {
        const int Width = 160, Height = 128, Points = 4096;
        const double Res = 32, MinX = -1000, MinY = -3000, Ridge = 400;
        static readonly double[] Low = Light(6);

        static double[] Light(double degrees) =>
            new[] { Math.Cos(degrees * Math.PI / 180), 0, Math.Sin(degrees * Math.PI / 180) };

        MountainShade _shade;

        [SetUp]
        public void SetUp()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            Shader.SetGlobalVector("_CloudShadeAt", Vector4.zero); // no clouds, whatever drew before
            Shader.SetGlobalTexture("_CloudShade", Texture2D.whiteTexture);
            var z = new float[Width * Height];
            for (int i = 0; i < z.Length; i++) z[i] = (float)Math.Max(0, Ridge - 0.7 * Math.Abs(i % Width - 90) * Res);
            _shade = new MountainShade(new HorizonMap(() => new HorizonGrid(MinX, MinY, Res, Width, Height, z), work => work()));
        }

        [TearDown]
        public void TearDown() => _shade?.Dispose();

        void Frames(double[] light, double strength)
        {
            for (int i = 0; i < 2; i++) _shade.Frame(light, strength, 10); // the first asks for the map, the second takes it
        }

        /// <summary>the direct sun's share that the shader gives at points all over the map and round it</summary>
        static float[] Drawn(out (double x, double y)[] at) => Array.ConvertAll(Shares(out at), v => v.x);

        /// <summary>x the direct sun, y the light scattered into the snow</summary>
        static Vector2[] Shares(out (double x, double y)[] at)
        {
            var cs = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/HorizonCheck.compute");
            var rnd = new System.Random(217);
            at = new (double, double)[Points];
            var ws = new Vector4[Points];
            for (int i = 0; i < Points; i++)
            {
                at[i] = (MinX + (rnd.NextDouble() * 1.2 - 0.1) * Width * Res, MinY + (rnd.NextDouble() * 1.2 - 0.1) * Height * Res);
                ws[i] = WorldFrame.ToUnity(at[i].x, at[i].y, 3000);
            }
            var got = new Vector2[Points];
            ComputeBuffer a = new ComputeBuffer(Points, 16), o = new ComputeBuffer(Points, 8);
            try
            {
                a.SetData(ws);
                int k = cs.FindKernel("Sun");
                cs.SetBuffer(k, "At", a); cs.SetBuffer(k, "Out", o);
                cs.Dispatch(k, Points / 64, 1, 1);
                o.GetData(got);
            }
            finally { a.Release(); o.Release(); }
            return got;
        }

        [Test]
        public void TheShadersShadeWhereTheSprayIsShaded([Values(1, 0.6)] double strength)
        {
            Frames(Low, strength);
            var got = Drawn(out var at);
            int dark = 0, bright = 0, off = 0;
            for (int i = 0; i < Points; i++)
            {
                double want = _shade.Sun(at[i].x, at[i].y).Value;
                if (Math.Abs(want - got[i]) > 0.06) off++;
                if (want < 1 - strength + 0.01) dark++;
                if (want > 0.99) bright++;
            }
            // the GPU blends between cells in 256 steps: a point on the soft edge right at the crest can differ
            Assert.LessOrEqual(off, Points / 500, "the same share");
            Assert.Greater(dark, Points / 20, "the ridge shades some");
            Assert.Greater(bright, Points / 4, "and leaves most in the sun");
        }

        [Test]
        public void TheScatteredLightLeavesLaterThanTheSunAndIsGoneInTheDeepShade()
        {
            Frames(Low, 1);
            int between = 0, deep = 0;
            foreach (var share in Shares(out _))
            {
                Assert.GreaterOrEqual(share.y, share.x - 1e-4f, "never less than the direct sun");
                if (share.x > 0.999f) Assert.AreEqual(1f, share.y, 1e-3f, "all of it in the sun");
                if (share.x < 0.001f && share.y > 0.2f) between++;
                if (share.y < 0.001f) deep++;
            }
            Assert.Greater(between, 20, "it fades out past where the sun leaves the slope");
            Assert.Greater(deep, 20, "behind the ridge there is none");
        }

        [Test]
        public void ShadowsOffAndOnAgainInTheRide()
        {
            Frames(Low, 1);
            var shaded = Drawn(out _);
            _shade.On = false;
            Frames(Low, 1);
            Assert.That(Drawn(out _), Has.All.EqualTo(1f), "Shadows off: no shade");
            Assert.IsNull(_shade.Sun(0, 0), "and the spray looks for a ridge itself");
            _shade.On = true;
            _shade.Frame(Low, 1, 0);
            Assert.AreEqual(shaded, Drawn(out _), "back at once, from the map it kept");
        }

        [Test]
        public void NoneBeforeTheFirstMapAndItComesInSmoothly()
        {
            _shade.Frame(Low, 1, 0.1f); // asks for the map
            Assert.That(Drawn(out _), Has.All.EqualTo(1f));
            Assert.IsNull(_shade.Sun(0, 0));
            _shade.Frame(Low, 1, 0.25f);
            Assert.That(Mathf.Min(Drawn(out _)), Is.EqualTo(0.75f).Within(1e-4f), "a quarter of a second in");
        }

        [Test]
        public void ClosedLeavesNoShadeBehind()
        {
            Frames(Low, 1);
            _shade.Dispose();
            Assert.That(Drawn(out _), Has.All.EqualTo(1f), "the next resort, or a still without it, starts with none");
        }
    }
}
