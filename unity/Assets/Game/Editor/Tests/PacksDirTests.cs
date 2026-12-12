using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>FEAT-488: -packs is where every pack reader looks (PackStream.DefaultPacksDir), over SBA_PACKS.</summary>
    public sealed class PacksDirTests
    {
        string _env;

        [SetUp] public void Keep() => _env = Environment.GetEnvironmentVariable("SBA_PACKS");

        [TearDown]
        public void Restore()
        {
            Environment.SetEnvironmentVariable("SBA_PACKS", _env);
            GameOptions.Current = null;
        }

        [Test]
        public void PacksOptionWinsOverTheVariable()
        {
            Environment.SetEnvironmentVariable("SBA_PACKS", Path.GetFullPath("from-env"));
            GameOptions.Current = GameOptions.Parse(new[] { "-packs", "relative-packs" });
            Assert.AreEqual(Path.GetFullPath("relative-packs"), PackStream.DefaultPacksDir(), "-packs, as a full path");
            GameOptions.Current = GameOptions.Parse(new string[0]);
            Assert.AreEqual(Path.GetFullPath("from-env"), PackStream.DefaultPacksDir(), "no -packs: SBA_PACKS");
        }
    }
}
