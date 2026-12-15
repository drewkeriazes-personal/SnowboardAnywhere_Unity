using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>What the core asks of its host, recorded: uploads per chunk, the chunks drawn, released and failed builds.</summary>
    sealed class TestHost : ITerrainHost
    {
        public bool CoverReady { get; set; } = true;
        public readonly Dictionary<TerrainChunk, int> Uploads = new Dictionary<TerrainChunk, int>();
        public readonly HashSet<TerrainChunk> On = new HashSet<TerrainChunk>();
        public readonly HashSet<TerrainChunk> Released = new HashSet<TerrainChunk>();
        public readonly ConcurrentQueue<Exception> Failures = new ConcurrentQueue<Exception>();

        public void Upload(TerrainChunk c, TerrainVertex[] vertices, float minY, float maxY)
        {
            Assert.AreEqual(ChunkMesh.VertexCount, vertices.Length, "a whole chunk's vertices");
            Assert.LessOrEqual(minY, maxY);
            Uploads[c] = Uploads.TryGetValue(c, out int n) ? n + 1 : 1;
        }

        public void WriteEdge(TerrainChunk c, float minY, float maxY) => Assert.LessOrEqual(minY, maxY);

        public void Show(TerrainChunk c, bool on)
        {
            Assert.AreNotEqual(on, On.Contains(c), "Show only changes what is drawn");
            if (on) On.Add(c); else On.Remove(c);
        }

        public void Release(TerrainChunk c) { Released.Add(c); On.Remove(c); }

        public void BuildFailed(Exception e) => Failures.Enqueue(e);
    }

    /// <summary>The packs as the game finds them (-packs, SBA_PACKS, else packs/ beside the checkout), and settling a terrain.</summary>
    static class Terrains
    {
        static readonly string Assets = FindAssets();

        static string FindAssets()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures")) && Directory.Exists(Path.Combine(d.FullName, "unity")))
                    return Path.Combine(d.FullName, "unity", "Assets");
            throw new DirectoryNotFoundException("no checkout (fixtures/ and unity/) above " + TestContext.CurrentContext.TestDirectory);
        }

        /// <summary>packs/&lt;slug&gt;, ignoring the test when it is not there</summary>
        public static string PackDir(string slug)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(null, Assets), slug);
            // CI unpacks synth into the checkout's own packs/ (checks.yml), as EngineFree.Tests' Repo.PackDir reads it
            string inCheckout = Path.Combine(Assets, "..", "..", "packs", slug);
            if (!File.Exists(Path.Combine(dir, "meta.json")) && File.Exists(Path.Combine(inCheckout, "meta.json"))) dir = Path.GetFullPath(inCheckout);
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no {slug} pack at {dir} (set SBA_PACKS)");
            return dir;
        }

        /// <summary>the game's shipped contract, the file ShippedContract reads from StreamingAssets</summary>
        public static PackContract Contract => PackContract.Load(Path.Combine(Assets, "StreamingAssets"));

        /// <summary>a file under the checkout's fixtures/</summary>
        public static string Fixture(params string[] parts) =>
            Path.GetFullPath(Path.Combine(Assets, "..", "..", "fixtures", Path.Combine(parts)));

        /// <summary>a quadtree on the pack at <paramref name="dir"/>; <paramref name="treeLines"/> off: -notreelines</summary>
        public static TerrainQuadtree Open(string dir, TestHost host, ConcurrentQueue<string> log, bool treeLines = true) =>
            new TerrainQuadtree(new PackStream(PackReader.Load(dir), log.Enqueue), host, treeLines)
            {
                MaxBuilds = int.MaxValue,
                MaxUploads = int.MaxValue,
            };

        /// <summary>
        /// Tick round (x, y), <paramref name="eye"/> m over the ground, until every wanted chunk is built and stitched;
        /// <paramref name="eachTick"/> after every Tick
        /// </summary>
        public static void Settle(TerrainQuadtree t, double x, double y, double eye, bool finishEachTick = false, Action eachTick = null)
        {
            t.Finish();
            double z = t.Tiles.GroundNow(x, y) + eye;
            var t0 = DateTime.UtcNow;
            do
            {
                t.Tick(x, y, z);
                eachTick?.Invoke();
                if (finishEachTick) t.Finish();
                if (t.Busy || t.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!t.Settled);
        }

        /// <summary>Tick until nothing builds and no tile is on its way (what is left waits on the host)</summary>
        public static void Idle(TerrainQuadtree t, double x, double y, double z)
        {
            var t0 = DateTime.UtcNow;
            while (true)
            {
                t.Tick(x, y, z);
                if (!t.Busy && t.Tiles.Pending == 0) return;
                Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "idle");
            }
        }

        /// <summary>the drawn chunk holding (x, y), or null</summary>
        public static TerrainChunk ShownAt(TerrainQuadtree t, double x, double y)
        {
            foreach (var c in t.Shown)
                if (x >= c.MinX && x < c.MinX + c.Size && y >= c.MinY && y < c.MinY + c.Size) return c;
            return null;
        }

        /// <summary>the side of the quadtree's root, m (the far set's larger extent)</summary>
        public static double RootSize(PackReader p)
        {
            var far = p.Far ?? p.Mid ?? p.Fine;
            return Math.Max(far.Meta.MaxX - far.Meta.MinX, far.Meta.MaxY - far.Meta.MinY);
        }
    }
}
