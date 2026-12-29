using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The ice the terrain shader draws under the trees against the ice ridden there (<see cref="SnowIce.Share"/>), on a small
    /// made-up canopy grid sent through <see cref="TerrainLook"/>
    /// </summary>
    public sealed class TerrainIceTests
    {
        const int W = 16, H = 12, Points = 4096;
        const double West = -30, South = 50, Cell = 10;
        string _dir;

        [SetUp]
        public void MakePack()
        {
            _dir = Path.Combine(Path.GetTempPath(), "sba-ice-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            var random = new System.Random(208);
            var texture = new Texture2D(W, H, TextureFormat.RGB24, false);
            texture.SetPixels32(Enumerable.Range(0, W * H).Select(_ => (byte)random.Next(256)).Select(v => new Color32(v, v, v, 255)).ToArray());
            File.WriteAllBytes(Path.Combine(_dir, "canopy.png"), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            WriteMeta($",\"canopy\":{{\"res\":{Cell},\"minX\":{West},\"minY\":{South},\"w\":{W},\"h\":{H},\"file\":\"canopy.png\"}}");
        }

        void WriteMeta(string canopy) => File.WriteAllText(Path.Combine(_dir, "meta.json"),
            "{\"slug\":\"ice\",\"zRange\":[0,4000],\"terrain\":{}" + canopy + "}");

        [TearDown]
        public void Clean()
        {
            Shader.SetGlobalVector("_SnowStandRect", Vector4.zero);
            Directory.Delete(_dir, true);
        }

        PackReader Look()
        {
            var pack = PackReader.Load(_dir);
            var look = TerrainLook.Begin(pack);
            var start = DateTime.UtcNow;
            while (!look.Poll())
            {
                Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - start).TotalSeconds, 60, "the look gets ready");
            }
            return pack;
        }

        /// <summary>the shader's and the sim's ice at points on the grid and up to 40 m off it</summary>
        static void Compare(PackReader pack, SnowWorld world)
        {
            var random = new System.Random(526);
            float In(double from, double to) => (float)(from + (to - from) * random.NextDouble());
            var at = new Vector4[Points];
            var faces = new Vector4[Points];
            for (int i = 0; i < Points; i++)
            {
                at[i] = new Vector4(In(West - 40, West + W * Cell + 40), In(South - 40, South + H * Cell + 40), In(2400, 3600),
                    i % 2 == 0 ? In(0, 1) : 0);
                faces[i] = new Vector4(In(-0.5, 0.5), In(-0.5, 0.5), i % 3 == 0 ? In(0, 1) : 0);
            }
            TerrainLook.SetIce(world);
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/IceCheck.compute");
            int k = cs.FindKernel("Ice");
            cs.SetTexture(k, "_SnowStand", Shader.GetGlobalTexture("_SnowStand"));
            foreach (string v in new[] { "_SnowStandRect", "_SnowIceGround", "_SnowIceDay" }) cs.SetVector(v, Shader.GetGlobalVector(v));
            var got = new float[Points];
            using (ComputeBuffer a = new ComputeBuffer(Points, 16), f = new ComputeBuffer(Points, 16), o = new ComputeBuffer(Points, 4))
            {
                a.SetData(at); f.SetData(faces);
                cs.SetBuffer(k, "At", a); cs.SetBuffer(k, "Faces", f); cs.SetBuffer(k, "Out", o);
                cs.Dispatch(k, Points / 64, 1, 1);
                o.GetData(got);
            }
            var ice = new SnowIce(world);
            int sheltered = 0;
            for (int i = 0; i < Points; i++)
            {
                Vector4 p = at[i], f = faces[i];
                double want = ice.Share(p.z, f.x, f.y, p.w, f.z, pack.CanopyAt(p.x, p.y));
                // the GPU blends between cells in 256 steps
                Assert.That(got[i], Is.EqualTo(want).Within(0.01), $"at {p}, facing {f}");
                if (Math.Abs(want - ice.Share(p.z, f.x, f.y, p.w, f.z, 0)) > 0.05) sheltered++;
            }
            if (pack.Canopy != null) Assert.That(sheltered, Is.GreaterThan(Points / 20), "points where the trees change the ice");
        }

        static SnowWorld Spring(double hour) => new SnowWorld { hour = hour, day = SnowDay.spring, zLow = 2475, zHigh = 3500 };

        [Test]
        public void TheIceDrawnUnderTheTreesIsTheIceRidden()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            Compare(Look(), Spring(8));
        }

        [Test]
        public void APackWithNoGridAfterOneWithItDrawsOpenGround()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            Look();
            WriteMeta("");
            Compare(Look(), Spring(8));
        }

        [Test]
        public void AGridThatDoesNotDecodeIsHeardAndDrawsOpenGround()
        {
            File.WriteAllText(Path.Combine(_dir, "canopy.png"), "not a picture");
            LogAssert.Expect(LogType.Exception, new Regex(".*"));
            Look();
            Assert.That(Shader.GetGlobalVector("_SnowStandRect").z, Is.LessThan(-1e6f), "a grid far from the mountain");
        }
    }
}
