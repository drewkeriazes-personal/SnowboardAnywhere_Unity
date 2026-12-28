using System;
using System.IO;
using System.Linq;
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
    /// The ski lines on their way to the shader (<see cref="SkiLineMap"/>) on a small made-up pack, 2 km of open snow falling
    /// to the south, and the grooves the shader makes of them. The GPU tests are skipped without compute shaders.
    /// </summary>
    public sealed class SkiLineMapTests
    {
        const int Tile = 128;
        const double Low = -1024;
        static readonly Vector3 LowSun = new Vector3(0.9f, 0, 0.436f);
        string _dir;
        SkiLineMap _lines;

        [SetUp]
        public void MakePack()
        {
            _dir = Path.Combine(Path.GetTempPath(), "sba-lines-" + Guid.NewGuid().ToString("N"));
            Write("mid", TextureFormat.RGB24, row =>
            {
                double height = 3000 + 0.4 * Mathf.Clamp((float)(Low + (row + 0.5) * 16), -600, 600) + 32768;
                return new Color32((byte)(height / 256), (byte)(height % 256), (byte)(height % 1 * 256), 255);
            });
            Write("mask", TextureFormat.RGBA32, _ => new Color32(0, 0, 0, 0));
            string Grid(int res) => $"{{\"res\":{res},\"tileSize\":{Tile},\"tilesX\":1,\"tilesY\":1,\"minX\":{Low},\"minY\":{Low},"
                + $"\"maxX\":{-Low},\"maxY\":{-Low}}}";
            File.WriteAllText(Path.Combine(_dir, "meta.json"),
                $"{{\"slug\":\"lines\",\"zRange\":[0,4000],\"terrain\":{{\"mid\":{Grid(16)}}},\"mask\":{Grid(16)}}}");
        }

        /// <summary>one tile, the same all along a row; rows from the south</summary>
        void Write(string set, TextureFormat format, Func<int, Color32> row)
        {
            Directory.CreateDirectory(Path.Combine(_dir, set));
            var texture = new Texture2D(Tile, Tile, format, false);
            texture.SetPixels32(Enumerable.Range(0, Tile * Tile).Select(i => row(i / Tile)).ToArray());
            File.WriteAllBytes(Path.Combine(_dir, set, "0_0.png"), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        [TearDown]
        public void Clean()
        {
            _lines?.Dispose();
            _lines = null;
            SkiLineMap.SetDay(0, 0, 0);
            Directory.Delete(_dir, true);
        }

        SkiLineMap Settled()
        {
            var lines = new SkiLineMap(PackReader.Load(_dir));
            var start = DateTime.UtcNow;
            for (lines.Frame(0); !lines.Ready; lines.Frame(0))
            {
                Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - start).TotalSeconds, 60, "the bake ends");
            }
            return lines;
        }

        static Vector4 At => Shader.GetGlobalVector("_SkiLineAt");
        static Vector4 Day => Shader.GetGlobalVector("_SkiLineDay");

        [Test]
        public void TheLinesReachTheShaderAndGoWithTheResort()
        {
            SkiLineMap.SetDay(0, 0.5, 1);
            _lines = Settled();
            Assert.That(At.z * At.w, Is.Positive, "cells");
            Assert.That(Shader.GetGlobalTexture("_SkiLineCells").width, Is.EqualTo((int)At.z));
            Assert.That(new Vector2(Day.x, Day.y), Is.EqualTo(new Vector2(0, 0.5f)));
            Assert.That(Day.z, Is.InRange(0.2f, 0.4f), "a still draws them at their full depth");
            _lines.Dispose();
            Assert.That(At, Is.EqualTo(Vector4.zero));
        }

        [Test]
        public void ThePackWithoutAMaskHasNoneAndIsReady()
        {
            string meta = Path.Combine(_dir, "meta.json");
            File.WriteAllText(meta, File.ReadAllText(meta).Replace("\"mask\"", "\"other\""));
            _lines = new SkiLineMap(PackReader.Load(_dir));
            Assert.That(_lines.Ready);
            Assert.That(At, Is.EqualTo(Vector4.zero));
        }

        [Test]
        public void ABakeThatFailsIsHeardAndTheTerrainGoesOn()
        {
            File.WriteAllText(Path.Combine(_dir, "mask", "0_0.png"), "not a picture");
            LogAssert.Expect(LogType.Exception, new Regex(".*"));
            _lines = Settled();
            Assert.That(At, Is.EqualTo(Vector4.zero));
        }

        [Test]
        public void TheNextResortsLinesOutliveTheLastOnes()
        {
            var last = Settled();
            _lines = Settled();
            var at = At;
            last.Dispose();
            Assert.That(At, Is.EqualTo(at).And.Not.EqualTo(Vector4.zero));
            Assert.That(Shader.GetGlobalTexture("_SkiLineCells") != null, "its texture is still there");
        }

        [Test]
        public void ClosedInTheMiddleOfABakeItDrawsNothing()
        {
            _lines = new SkiLineMap(PackReader.Load(_dir));
            _lines.Frame(0);
            _lines.Dispose();
            Assert.That(_lines.Ready);
            Thread.Sleep(500);
            _lines.Frame(0);
            Assert.That(At, Is.EqualTo(Vector4.zero));
        }

        static Vector4[] Look(Vector4[] at)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Terrain/Editor/Tests/SkiLinesCheck.compute");
            var got = new Vector4[at.Length];
            using ComputeBuffer a = new ComputeBuffer(at.Length, 16), o = new ComputeBuffer(at.Length, 16);
            a.SetData(at);
            int k = cs.FindKernel("Lines");
            foreach (string map in new[] { "_SkiLineCells", "_SkiLinePoints" }) cs.SetTexture(k, map, Shader.GetGlobalTexture(map));
            cs.SetVector("_SkiLineAt", At);
            cs.SetVector("_SkiLineDay", Day);
            cs.SetVector("_ToSun", LowSun);
            cs.SetBuffer(k, "In", a);
            cs.SetBuffer(k, "Out", o);
            cs.Dispatch(k, (at.Length + 63) / 64, 1, 1);
            o.GetData(got);
            return got;
        }

        /// <summary>a hundred metres of the face at 5 cm east and 1 m north, looked at with pixels this wide</summary>
        static Vector4[] Face(float pixel) => Look(Enumerable.Range(0, 60).SelectMany(row =>
            Enumerable.Range(0, 8000).Select(col => new Vector4(-200 + col * 0.05f, 100 + row, pixel, 0))).ToArray());

        [Test]
        public void ALineIsAsMuchOfTheSnowFarOffAsNearUntilItIsGone()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            SkiLineMap.SetDay(0, 1, 1);
            _lines = Settled();
            float near = Face(0.02f).Sum(s => s.z), away = Face(1.2f).Sum(s => s.z);
            Assert.That(near, Is.GreaterThan(100), "lines on this face");
            Assert.That(away, Is.InRange(near, 2.5f * near), "no less of it a kilometre off, and not much more");
            // the most of it is where two lines cross: 0.84 of the snow at 0.6 a line, and 1 if a wide pixel did not thin them
            Assert.That(Face(1.2f).Max(s => s.z), Is.LessThan(0.9f * Face(0.02f).Max(s => s.z)), "wider, so weaker");
            float grazed = Face(4).Sum(s => s.z);
            Assert.That(grazed, Is.InRange(near, 5 * near), "still there where a turn runs across a view along the snow");
            Assert.That(Face(8).Max(s => s.z), Is.Zero, "gone before all of a view is a few pixels");
            Assert.That(Face(0.02f).Max(s => s.w), Is.InRange(0.1f, 1f), "dark by its own shadow");
        }

        [Test]
        public void TheDaysShareIsWhatShows()
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            _lines = Settled();
            float Between(double from, double to)
            {
                SkiLineMap.SetDay(from, to, 1);
                return Face(0.3f).Sum(s => s.z);
            }
            Assert.That(Between(0, 0), Is.Zero, "before first chair");
            Assert.That(Between(0.4, 0.4), Is.Zero, "in a storm");
            float half = Between(0, 0.5), all = Between(0, 1), later = Between(0.5, 1);
            Assert.That(half, Is.LessThan(all));
            Assert.That(later, Is.LessThan(all));
            Assert.That(half + later, Is.GreaterThan(all * 0.99f));
        }
    }
}
