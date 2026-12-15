using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The checkout these tests run from: its fixtures, StreamingAssets, and the packs as the game finds them.</summary>
    static class Repo
    {
        public static readonly string Root = FindRoot();
        public static string Assets => Path.Combine(Root, "unity", "Assets");
        public static string StreamingAssets => Path.Combine(Assets, "StreamingAssets");

        /// <summary>the packs folder by the game's own rule (-packs, SBA_PACKS, else packs/ beside the checkout)</summary>
        public static string Packs => PackStream.DefaultPacksDir(null, Assets);

        /// <summary>the contract the game ships, the file ShippedContract reads</summary>
        public static PackContract Contract => PackContract.Load(StreamingAssets);

        static string FindRoot()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures")) && Directory.Exists(Path.Combine(d.FullName, "unity")))
                    return d.FullName;
            throw new DirectoryNotFoundException("no checkout (fixtures/ and unity/) above " + TestContext.CurrentContext.TestDirectory);
        }

        public static Dictionary<string, object> Fixture(params string[] parts) =>
            (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(Root, "fixtures", Path.Combine(parts))));

        /// <summary>packs/&lt;slug&gt;, ignoring the test when it is not there</summary>
        public static string PackDir(string slug)
        {
            string dir = Path.Combine(Packs, slug);
            // CI unpacks synth into the checkout's own packs/ (checks.yml), where the other test projects read it
            string inCheckout = Path.Combine(Root, "packs", slug);
            if (!File.Exists(Path.Combine(dir, "meta.json")) && File.Exists(Path.Combine(inCheckout, "meta.json"))) dir = inCheckout;
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no {slug} pack at {dir} (set SBA_PACKS)");
            return dir;
        }

        /// <summary>a throwaway pack in a temp folder with synth's meta and nothing else, for broken and missing files</summary>
        public static string TempPack()
        {
            string meta = Path.Combine(PackDir("synth"), "meta.json");
            string dir = Path.Combine(Path.GetTempPath(), "sba-pack-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.Copy(meta, Path.Combine(dir, "meta.json"));
            return dir;
        }

        /// <summary>calls <paramref name="step"/> until <paramref name="done"/>, failing after 30 s</summary>
        public static void Until(Func<bool> done, Action step, string what)
        {
            var t0 = DateTime.UtcNow;
            while (!done())
            {
                if ((DateTime.UtcNow - t0).TotalSeconds > 30) Assert.Fail("timed out waiting for " + what);
                step();
                System.Threading.Thread.Sleep(2);
            }
        }
    }
}
