using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The far relief on its way to the shader (<see cref="TerrainRelief"/>), on a small made-up pack: 4 km of mid heights on
    /// an even slope to the east, 16 km of far heights on a gentler one. The GPU test is skipped without compute shaders.
    /// </summary>
    public sealed class TerrainReliefTests
    {
        const int Tile = 128;
        const double MidRise = 1, FarRise = 0.25;
        static readonly Vector3 Up = Vector3.up;
        string _dir;
        TerrainRelief _relief;

        [SetUp]
        public void MakePack()
        {
            _dir = Path.Combine(Path.GetTempPath(), "sba-relief-" + Guid.NewGuid().ToString("N"));
            WriteTiles("mid", 16, 4, MidRise);
            WriteTiles("far", 128, 2, FarRise);
            WriteMeta("");
        }

        void WriteMeta(string more) => File.WriteAllText(Path.Combine(_dir, "meta.json"),
            "{" + more + "\"slug\":\"relief\",\"zRange\":[0,40000],\"terrain\":{" + Grid("mid", 16, 4) + "," + Grid("far", 128, 2) + "}}");

        [TearDown]
        public void Clean()
        {
            _relief?.Dispose();
            _relief = null;
            TerrainRelief.SetFarRock(FarRock.Both);
            Directory.Delete(_dir, true);
        }

        /// <summary>the south-west corner of a square set round the origin</summary>
        static double Min(double res, int tiles) => -res * Tile * tiles / 2;

        /// <summary>every number here is whole, so no culture writes it another way</summary>
        static string Grid(string name, double res, int tiles)
        {
            double lo = Min(res, tiles);
            return $"\"{name}\":{{\"res\":{res},\"tileSize\":{Tile},\"tilesX\":{tiles},\"tilesY\":{tiles},"
                + $"\"minX\":{lo},\"minY\":{lo},\"maxX\":{-lo},\"maxY\":{-lo}}}";
        }

        void WriteTiles(string name, double res, int tiles, double rise)
        {
            Directory.CreateDirectory(Path.Combine(_dir, name));
            var texture = new Texture2D(Tile, Tile, TextureFormat.RGB24, false);
            var pixels = new Color32[Tile * Tile];
            for (int tx = 0; tx < tiles; tx++)
            {
                for (int i = 0; i < pixels.Length; i++)
                {
                    double height = 20000 + rise * (Min(res, tiles) + (tx * Tile + i % Tile + 0.5) * res) + 32768;
                    pixels[i] = new Color32((byte)(height / 256), (byte)(height % 256), (byte)(height % 1 * 256), 255);
                }
                texture.SetPixels32(pixels);
                byte[] png = texture.EncodeToPNG();
                for (int ty = 0; ty < tiles; ty++) File.WriteAllBytes(Path.Combine(_dir, name, $"{tx}_{ty}.png"), png);
            }
            Object.DestroyImmediate(texture);
        }

        static void Settle(TerrainRelief relief)
        {
            var start = DateTime.UtcNow;
            while (!relief.Ready)
            {
                relief.Frame();
                Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - start).TotalSeconds, 60, "the bake ends");
            }
        }

        static float On => Shader.GetGlobalFloat("_TerrainReliefOn");

        [Test]
        public void TheMapsReachTheShaderAndThePacksSetsStayAsTheyWere()
        {
            var pack = PackReader.Load(_dir);
            _relief = new TerrainRelief(pack);
            Assert.AreEqual(0, On, "nothing to draw yet");
            Settle(_relief);
            Assert.AreEqual(1, On);
            Assert.AreEqual(new Vector4(-4096, -4096, 1 / 8192f, 1 / 8192f), Shader.GetGlobalVector("_TerrainReliefMidAt"));
            Assert.AreEqual(256, Shader.GetGlobalTexture("_TerrainReliefMid").width, "32 m cells");
            Assert.AreEqual(256, Shader.GetGlobalTexture("_TerrainReliefFar").width, "128 m cells");
            Assert.AreEqual(0, pack.Mid.LoadedCount + pack.Far.LoadedCount, "the ground's heights read only what was streamed");
        }

        [Test]
        public void AMapThatFailsIsLeftOutAndTheOtherIsDrawn()
        {
            File.WriteAllText(Path.Combine(_dir, "mid", "0_0.png"), "not a picture");
            LogAssert.Expect(LogType.Exception, new Regex("."));
            _relief = new TerrainRelief(PackReader.Load(_dir));
            Settle(_relief);
            Thread.Sleep(100); // the worker logs the failure just after it counts the bake as done
            Assert.AreEqual(1, On);
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_TerrainReliefMidAt"));
            Assert.AreNotEqual(Vector4.zero, Shader.GetGlobalVector("_TerrainReliefFarAt"));
        }

        [Test]
        public void AResortClosedDuringItsBakeDrawsNothing()
        {
            _relief = new TerrainRelief(PackReader.Load(_dir));
            _relief.Frame();
            _relief.Dispose();
            for (int i = 0; i < 300; i++)
            {
                _relief.Frame();
                Thread.Sleep(1);
            }
            Assert.AreEqual(0, On);
        }

        [Test]
        public void ClosingTheLastResortLeavesTheNextOnesMaps()
        {
            var last = new TerrainRelief(PackReader.Load(_dir));
            Settle(last);
            _relief = new TerrainRelief(PackReader.Load(_dir));
            Settle(_relief);
            last.Dispose();
            Assert.AreEqual(1, On);
            Assert.IsTrue(Shader.GetGlobalTexture("_TerrainReliefMid") != null, "its texture is still there");
        }

        [Test]
        public void TheShaderReadsMidOverFarAndPaintsItsRock()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            _relief = new TerrainRelief(PackReader.Load(_dir));
            Settle(_relief);
            var tilted = new Vector3(-0.6f, 0.8f, 0);
            var got = Run(4, new[]
            {
                (new Vector4(0, 0, 0, 0), Up),             // 0 the middle of mid, 45 degrees: rock
                (new Vector4(6000, 0, 0, 0), Up),          // 1 far alone, 14 degrees: snow
                (new Vector4(40000, 0, 0.4f, 0), tilted),  // 2 past both: the chunk's own normal and rock
                (new Vector4(0, 0, 0, 1), Up),             // 3 the middle on a powder day
                (new Vector4(6000, 0, 0, 0), Up),          // 4 the gentle slope where summer is bare rock
            });
            AssertNormal(MidRise, got[0], "mid's slope");
            Assert.AreEqual(1, got[0].w, 0.02, "all of a 45 degree face is rock");
            Assert.Less(got[1].x, 0.15, "the rock's own dark tone, not the snow's");
            AssertNormal(FarRise, got[2], "far's slope where mid ends");
            Assert.AreEqual(0, got[2].w, 0.02, "and no rock on it");
            Assert.AreEqual(tilted.x, got[4].x, 1e-3, "the chunk's own slope past the maps");
            Assert.AreEqual(0.4, got[4].w, 1e-3, "the rock drawn there stays");
            Assert.AreEqual(0, got[5].w, "nothing known");
            Assert.AreEqual(0.5, got[6].w, 0.02, "new snow hides half of it");
            Assert.AreEqual(0, got[8].w, 0.02, "scree on a gentle slope lies under the snow");
        }

        /// <summary>a winter layer that knows all of mid: rock over its west half, snow over its east</summary>
        void WriteWinterRock()
        {
            var texture = new Texture2D(Tile, Tile, TextureFormat.RGB24, false);
            var pixels = new Color32[Tile * Tile];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32((byte)(i % Tile < Tile / 2 ? 255 : 0), 255, 0, 255);
            texture.SetPixels32(pixels);
            File.WriteAllBytes(Path.Combine(_dir, "winter-rock.png"), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            WriteMeta("\"winterRock\":{\"res\":64,\"minX\":-4096,\"minY\":-4096,\"w\":128,\"h\":128,\"file\":\"winter-rock.png\"},");
        }

        [Test]
        public void TheWinterRockTakesOverFromSteepAndSummerRockWhereItKnows()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            WriteWinterRock();
            _relief = new TerrainRelief(PackReader.Load(_dir));
            Settle(_relief);
            var points = new[] { (new Vector4(-1500, 0, 0, 0), Up), (new Vector4(1500, 0, 0, 0), Up) };
            var both = Run(1, points);
            Assert.AreEqual(1, both[0].w, 0.02, "rock where the satellites saw it");
            Assert.AreEqual(0, both[2].w, 0.02, "a 45 degree face, bare in summer, that they saw white");
            TerrainRelief.SetFarRock(FarRock.Steepness);
            Assert.AreEqual(1, Run(1, points)[2].w, 0.02, "the switch, live: steepness alone");
        }

        [Test]
        public void AWinterLayerThatCannotBeReadLeavesSteepness()
        {
            WriteWinterRock();
            File.WriteAllText(Path.Combine(_dir, "winter-rock.png"), "not a picture");
            LogAssert.Expect(LogType.Warning, new Regex("winter rock left out"));
            _relief = new TerrainRelief(PackReader.Load(_dir));
            Settle(_relief);
            Assert.AreEqual(1, On);
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_TerrainWinterMix"));
        }

        [Test]
        public void ClosingAResortWithTheLayerSwitchesItOff()
        {
            WriteWinterRock();
            _relief = new TerrainRelief(PackReader.Load(_dir));
            Settle(_relief);
            Assert.AreEqual(1, Shader.GetGlobalVector("_TerrainWinterMix").x, "the layer counts");
            _relief.Dispose();
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_TerrainWinterMix"));
        }

        static void AssertNormal(double rise, Vector4 got, string what)
        {
            var want = new Vector3((float)-rise, 1, 0).normalized;
            Assert.AreEqual(want.x, got.x, 0.01, what);
            Assert.AreEqual(want.y, got.y, 0.01, what);
        }

        static Vector4[] Run(int bareInSummer, (Vector4 Point, Vector3 Normal)[] points)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/ReliefCheck.compute");
            int n = points.Length, kernel = cs.FindKernel("Relief");
            using var in0 = new ComputeBuffer(n, 16);
            using var in1 = new ComputeBuffer(n, 16);
            using var to = new ComputeBuffer(2 * n, 16);
            in0.SetData(Array.ConvertAll(points, p => p.Point));
            var normals = Array.ConvertAll(points, p => (Vector4)p.Normal);
            normals[bareInSummer].w = 1;
            in1.SetData(normals);
            cs.SetBuffer(kernel, "In0", in0);
            cs.SetBuffer(kernel, "In1", in1);
            cs.SetBuffer(kernel, "Out", to);
            foreach (string map in new[] { "_TerrainReliefMid", "_TerrainReliefFar" }) // a kernel does not see the globals
            {
                cs.SetTexture(kernel, map, Shader.GetGlobalTexture(map));
                cs.SetVector(map + "At", Shader.GetGlobalVector(map + "At"));
            }
            cs.SetTexture(kernel, "_TerrainWinterRock", Shader.GetGlobalTexture("_TerrainWinterRock") ?? Texture2D.blackTexture);
            cs.SetVector("_TerrainWinterMix", Shader.GetGlobalVector("_TerrainWinterMix"));
            cs.Dispatch(kernel, 1, 1, 1);
            var got = new Vector4[2 * n];
            to.GetData(got);
            return got;
        }
    }
}
