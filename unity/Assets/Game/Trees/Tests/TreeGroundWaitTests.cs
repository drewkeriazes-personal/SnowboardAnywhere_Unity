using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// BUG-088 (TS Vegetation and Rocks): a tree or rock cell put with a ground rect waits for TreeRenderer.GroundReady
    /// there before it goes up; once its ground was real the key stays grounded (a regenerated cell, an empty Put) until the
    /// cell is removed. On the GPU, with packs/vail (SBA_PACKS; skipped without it).
    /// </summary>
    public sealed class TreeGroundWaitTests
    {
        const string Shaders = "Assets/Game/Trees/Shaders/";
        /// <summary>a rect far off the pack: only the test's own slots are asked about it</summary>
        static readonly double[] Rect = { 1e7, 1e7, 1e7 + 100, 1e7 + 100 };
        static readonly (int, int, int) Key = (TreeRenderer.RockLayer, 9999, 9999);

        TreeRenderer trees;
        bool ready;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            trees = new GameObject("trees test").AddComponent<TreeRenderer>();
            trees.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(Shaders + "TreeCull.compute");
            trees.nearShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeNear.shader");
            trees.farShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeFar.shader");
            trees.bakeShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeBake.shader");
            trees.clumpShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "Clumps.shader");
            trees.clumpBakeShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ClumpBake.shader");
            trees.GroundReady = (x0, y0, x1, y1) => x0 != Rect[0] || ready; // every other rect is ready
            trees.Init(PackReader.Load(dir));
            var far = WorldFrame.ToUnity(1e7, 1e7, 0); // no tree cell in reach
            var t0 = DateTime.UtcNow;
            while (!trees.Ready || trees.Stream == null) // the held slots are tried again once both are up
            {
                trees.Tick(far);
                Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "the tree kit and the stream");
            }
        }

        [TearDown]
        public void Close() { if (trees != null) Object.DestroyImmediate(trees.gameObject); }

        void Put() => trees.Put(Key, new TreeGpu[1], new Bounds(Vector3.zero, Vector3.one), Rect);

        void Tick() => trees.Tick(WorldFrame.ToUnity(1e7, 1e7, 0));

        [Test]
        public void ACellWaitsForItsGroundAndStaysGroundedUntilRemoved()
        {
            Put();
            Assert.AreEqual(1, trees.Held, "held while the ground under it is coming");
            Tick();
            Assert.AreEqual(1, trees.Held, "still held");
            ready = true;
            Tick();
            Assert.AreEqual(0, trees.Held, "up once it is real");
            ready = false;
            Put();
            Assert.AreEqual(0, trees.Held, "a regenerated cell under a grounded key goes straight up");
            trees.Put(Key, new TreeGpu[0], new Bounds(), Rect);
            Put();
            Assert.AreEqual(0, trees.Held, "an empty Put keeps the key grounded");
            trees.Remove(Key);
            Put();
            Assert.AreEqual(1, trees.Held, "removed (the cell dropped): it waits again");
            trees.Remove(Key);
            Assert.AreEqual(0, trees.Held, "a held cell removed leaves nothing behind");
        }

        [Test]
        public void WithNoRectNothingWaits()
        {
            trees.Put(Key, new TreeGpu[1], new Bounds(Vector3.zero, Vector3.one));
            Assert.AreEqual(0, trees.Held);
        }
    }
}
