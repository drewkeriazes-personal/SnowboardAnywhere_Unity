using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using V3 = System.Numerics.Vector3;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// SkyShade.hlsl on the GPU against the model it copies (RiderShade, BuiltShadeMap): the rider standing, crouched on two skis
    /// and tilted in the air over sloping snow, and the picture of what is built, where the shader reads it
    /// </summary>
    public sealed class SkyShadeShaderTests
    {
        const int Points = 64 * 32;
        SkyShadeGlobals _globals;
        Texture2DArray _noTrees;
        float _diffuse;

        [SetUp]
        public void Begin()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            _globals = new SkyShadeGlobals();
            _diffuse = Shader.GetGlobalFloat("_SunDiffuse");
            Shader.SetGlobalFloat("_SunDiffuse", 1);
            _noTrees = new Texture2DArray(1, 1, 3, TextureFormat.RGBA32, false);
        }

        [TearDown]
        public void Clean()
        {
            _globals?.Dispose();
            if (_noTrees != null) Shader.SetGlobalFloat("_SunDiffuse", _diffuse);
            if (_noTrees != null) Object.DestroyImmediate(_noTrees);
        }

        float[] Left(Vector4[] at, Vector4[] normals)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/SkyShadeCheck.compute");
            int kernel = cs.FindKernel("Left");
            using var in0 = new ComputeBuffer(Points, 16);
            using var in1 = new ComputeBuffer(Points, 16);
            using var o = new ComputeBuffer(Points, 4);
            in0.SetData(at);
            in1.SetData(normals);
            cs.SetBuffer(kernel, "In0", in0);
            cs.SetBuffer(kernel, "In1", in1);
            cs.SetBuffer(kernel, "Out", o);
            cs.SetTexture(kernel, "_TerrainShade", _noTrees);
            cs.SetTexture(kernel, "_SkyShadeBuilt", Shader.GetGlobalTexture("_SkyShadeBuilt"));
            cs.Dispatch(kernel, Points / 64, 1, 1);
            var got = new float[Points];
            o.GetData(got);
            return got;
        }

        static double Drawn(double share) => SkyShade.Drawn(SkyShade.Dark * share, SkyShade.Strength);

        static RiderJoints Rider(V3 at, float lift, bool skis)
        {
            V3 P(float x, float y, float z) => at + new V3(x, y + lift, z);
            return new RiderJoints
            {
                Head = P(0.1f, 1.5f, 0.2f), Chest = P(0.05f, 1.2f, 0.1f), Hips = P(0, 0.8f, -0.05f),
                Left = (P(-0.3f, 0.5f, 0.15f), P(-0.27f, 0.12f, 0), P(-0.3f, 1, 0.1f), P(-0.5f, 0.9f, 0.2f)),
                Right = (P(0.3f, 0.5f, 0.15f), P(0.27f, 0.12f, 0), P(0.3f, 1, 0.1f), P(0.5f, 0.9f, 0.2f)),
                Plate = skis ? (P(-0.27f, 0.02f, 0), new V3(0, 0, 0.85f), new V3(0.05f, 0, 0))
                    : (P(0, 0.05f, 0), new V3(0.76f, 0.15f, 0), new V3(0, 0.05f, 0.13f)),
                Second = (P(0.27f, 0.02f, 0), new V3(0, 0, 0.85f), new V3(0.05f, 0, 0)),
                TwoPlates = skis,
            };
        }

        [TestCase(0, false)]
        [TestCase(0, true)]
        [TestCase(2, false)]
        public void TheRiderHidesWhatTheModelSays(float lift, bool skis)
        {
            var foot = new V3(3100, 2650, -4200); // a few kilometres out, where a float holds a millimetre
            var up = V3.Normalize(new V3(0.2f, 1, -0.1f));
            var shade = new RiderShade();
            shade.Set(Rider(foot, lift, skis), foot, up);
            _globals.Rider(shade);
            var random = new System.Random(1030);
            var at = new Vector4[Points];
            var n = new Vector4[Points];
            for (int i = 0; i < Points; i++)
            {
                float x = (float)(random.NextDouble() * 8 - 4), z = (float)(random.NextDouble() * 8 - 4);
                at[i] = new Vector3(foot.X + x, foot.Y - (up.X * x + up.Z * z) / up.Y, foot.Z + z);
                n[i] = new Vector3(up.X, up.Y, up.Z);
            }
            var got = Left(at, n);
            float darkest = 1;
            for (int i = 0; i < Points; i++)
            {
                double want = 1 - Drawn(shade.Share(new V3(at[i].x, at[i].y, at[i].z), up));
                Assert.AreEqual(want, got[i], 0.02, $"at {at[i].x - foot.X:F2}, {at[i].z - foot.Z:F2}");
                darkest = Math.Min(darkest, got[i]);
            }
            Assert.Less(darkest, lift > 0 ? 0.8f : 0.5f, "there is a shade to compare");
            _globals.Rider(null);
            Assert.That(Left(at, n), Is.All.EqualTo(1f), "none with him gone");
        }

        [Test]
        public void TheStrengthIsAGreySkysAndTheSunKeepsLife()
        {
            var foot = new V3(3100, 2650, -4200);
            var shade = new RiderShade();
            shade.Set(Rider(foot, 0, false), foot, V3.UnitY);
            _globals.Rider(shade);
            var at = new Vector4[Points];
            var n = new Vector4[Points];
            for (int i = 0; i < Points; i++) (at[i], n[i]) = (new Vector3(foot.X, foot.Y, foot.Z + 0.2f + i * 0.001f), Vector3.up);
            double life = SkyShade.Dark * shade.Share(new V3(foot.X, foot.Y, foot.Z + 0.5f), V3.UnitY);
            var cases = new (float, double?, double)[]
            {
                (1, null, SkyShade.Strength), (1, 2, 2), (1, 0, 0), (0.25f, null, SkyShade.Strength), (0, 5, 1),
            };
            foreach (var (diffuse, asked, used) in cases)
            {
                Shader.SetGlobalFloat("_SunDiffuse", diffuse);
                SkyShadeGlobals.Strength(asked);
                Assert.AreEqual(1 - SkyShade.Drawn(life, used), Left(at, n)[300], 0.01, $"-skyShade {asked}, grey {diffuse}");
            }
        }

        [Test]
        public void ThePictureOfWhatIsBuiltLiesWhereItStands()
        {
            const double X = 3100, Y = -4200;
            var post = BuiltShape.Post(X + 5, Y - 9, 0.5, 12);
            _globals.Built(BuiltShadeMap.Make(X - BuiltShadeMap.Width / 2, Y - BuiltShadeMap.Width / 2, new[] { post }));
            var at = new Vector4[Points];
            var n = new Vector4[Points];
            for (int i = 0; i < Points; i++)
            {
                // the texels' middles, so the filter reads one
                at[i] = new Vector3((float)(X + (i % 64 - 32 + 0.5) * BuiltShadeMap.Texel), 0,
                    (float)(Y - 14 + (i / 64 + 0.5) * BuiltShadeMap.Texel));
                n[i] = Vector3.up;
            }
            var got = Left(at, n);
            for (int i = 0; i < Points; i++)
                Assert.AreEqual(1 - Drawn(post.Share(at[i].x, at[i].z)), got[i], 0.02, $"{at[i].x - X:F2}, {at[i].z - Y:F2}");
            at[0] = new Vector3((float)(X + BuiltShadeMap.Width), 0, (float)Y);
            Assert.AreEqual(1f, Left(at, n)[0], "nothing past the picture");
            _globals.Built(null);
            Assert.That(Left(at, n), Is.All.EqualTo(1f));
        }
    }
}
