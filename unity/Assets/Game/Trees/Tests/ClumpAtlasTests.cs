using System;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The clump atlases' way back from the GPU (AtlasReadback, ClumpCanopy): the bytes a render target holds come back as
    /// stored, a loop that ticks with no player frame still gets its atlases, and a canopy torn down before they are in
    /// leaves no render target behind. On the GPU; the canopy cases need packs/synth (SBA_PACKS; skipped without it).
    /// </summary>
    public sealed class ClumpAtlasTests
    {
        const string Shaders = "Assets/Game/Trees/Shaders/";
        const double Timeout = 60; // s

        TreeKitGpu _kit;
        ClumpCanopy _canopy;

        [SetUp]
        public void NeedsAGpu()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
        }

        [TearDown]
        public void Close()
        {
            _canopy?.Dispose();
            _kit?.Dispose();
            _canopy = null;
            _kit = null;
        }

        ClumpCanopy Bake()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir}");
            _kit = new TreeKitGpu(TreeKitAssets.Load());
            _canopy = new ClumpCanopy(PackReader.Load(dir), _kit, AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ClumpBake.shader"),
                AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "Clumps.shader"));
            return _canopy;
        }

        /// <summary>one frame's update at Trees Medium, with no blocks to place</summary>
        static void Tick(ClumpCanopy canopy)
        {
            Assert.IsTrue(Clumps.Band(0.6, out double near, out double fade, out double far), "Medium draws clumps");
            canopy.Update(WorldFrame.ToUnity(0, 0, 0), (float)near, (float)fade, (float)far, false);
        }

        static void Until(Func<bool> done, Action tick, string what)
        {
            var t0 = DateTime.UtcNow;
            while (!done())
            {
                tick();
                Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, Timeout, what);
            }
        }

        /// <summary>the clump bake's render targets alive now</summary>
        static int Targets() => Resources.FindObjectsOfTypeAll<RenderTexture>().Count(t => t.name.StartsWith("clump "));

        [TestCase(false)]
        [TestCase(true)]
        public void ALoopWithNoFrameGetsItsAtlases(bool switchedOffWhilePending)
        {
            int before = Targets();
            var canopy = Bake();
            Assert.AreEqual(1, canopy.Busy, "the atlases count as work until they are up");
            Tick(canopy);
            if (switchedOffWhilePending) canopy.Off();
            Until(() => canopy.Busy == 0, () => Tick(canopy), "the clump atlases");
            Assert.IsTrue(canopy.Albedo != null && canopy.Normal != null && canopy.Snow != null, "up, not failed");
            Assert.AreEqual(before + 1, Targets(), "only the normal atlas stays a render target");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TheBytesComeBackAsStored(bool srgb)
        {
            const int W = 64, H = 40;
            var bytes = new byte[W * H * 4];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * 7 + i / 256 * 13);
            var known = new Texture2D(W, H, TextureFormat.RGBA32, false, !srgb);
            var space = srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
            var target = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, space);
            try
            {
                known.SetPixelData(bytes, 0);
                known.Apply(false);
                target.Create();
                Graphics.CopyTexture(known, target);
                using var read = new AtlasReadback(target);
                Until(() => read.Done, read.Poll, "the read-back");
                Assert.IsNotNull(read.Bytes, "the read failed");
                CollectionAssert.AreEqual(bytes, read.Bytes);
                Assert.IsTrue(target == null, "the target is freed once its bytes are in");
            }
            finally
            {
                Object.DestroyImmediate(known);
                if (target != null) Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void DisposedWhileReadingLeavesNoTargets()
        {
            int before = Targets();
            Bake();
            Assert.AreEqual(before + 3, Targets(), "the albedo and snow still reading, and the normal");
            _canopy.Dispose();
            _canopy = null;
            Assert.AreEqual(before, Targets());
        }
    }
}
