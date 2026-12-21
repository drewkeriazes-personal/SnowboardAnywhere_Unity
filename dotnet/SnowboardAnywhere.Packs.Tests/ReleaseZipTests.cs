using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>
    /// The swap of a new pack in for the old one (TS getpackcheck, BUG-095): a rename Windows refuses while a virus scan
    /// or another program holds a file is tried again, and a lock that never clears puts the old pack back whole and says
    /// so. A fake move fails the renames it is told to, as TS's `flaky` rename.
    /// </summary>
    public sealed class ReleaseZipTests
    {
        static readonly int[] Waits = { 1, 1, 1 };
        string dir, dest, incoming, old;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "sba-swap-" + Guid.NewGuid().ToString("N"));
            dest = Path.Combine(dir, "vail");
            incoming = Path.Combine(dir, ".vail.incoming");
            old = Path.Combine(dir, ".vail.old");
            Pack(dest, "b1");
            Pack(incoming, "b2");
        }

        [TearDown]
        public void TearDown() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        static void Pack(string at, string build)
        {
            Directory.CreateDirectory(Path.Combine(at, "fine"));
            File.WriteAllText(Path.Combine(at, "meta.json"), $"{{\"slug\":\"vail\",\"build\":\"{build}\"}}");
            File.WriteAllText(Path.Combine(at, "fine", "0_0.png"), build);
        }

        string Build() => File.ReadAllText(Path.Combine(dest, "fine", "0_0.png"));
        string[] Leftovers() =>
            Directory.GetFileSystemEntries(dir).Select(Path.GetFileName).Where(n => n.Contains("incoming") || n.Contains(".old")).ToArray();

        /// <summary>a move that throws `fail` on its first `times` calls whose source matches `which`, then moves</summary>
        sealed class Flaky
        {
            public int Calls;
            readonly int times;
            readonly Func<string, bool> which;
            readonly Func<Exception> fail;
            int failed;

            public Flaky(int times, Func<string, bool> which, Func<Exception> fail)
            {
                this.times = times; this.which = which; this.fail = fail;
            }

            public void Move(string a, string b)
            {
                if (which(a))
                {
                    Calls++;
                    if (failed++ < times) throw fail();
                }
                Directory.Move(a, b);
            }
        }

        static bool IntoDest(string a) => a.EndsWith(".incoming", StringComparison.Ordinal);
        bool ToOld(string a) => a == dest;

        [Test]
        public async Task ALockedIncomingIsTriedAgainThenSwapped()
        {
            var f = new Flaky(2, IntoDest, () => new IOException("locked"));
            await ReleaseZip.SwapIn(incoming, dest, old, f.Move, Waits);
            Assert.That((Build(), f.Calls), Is.EqualTo(("b2", 3)), "refused twice, then in");
            Assert.That(Leftovers(), Is.Empty, "no temp folders left");
        }

        [Test]
        public async Task ALockedOldPackIsTriedAgainThenSwapped()
        {
            var f = new Flaky(1, ToOld, () => new UnauthorizedAccessException("busy"));
            await ReleaseZip.SwapIn(incoming, dest, old, f.Move, Waits);
            Assert.That((Build(), f.Calls), Is.EqualTo(("b2", 2)));
            Assert.That(Leftovers(), Is.Empty);
        }

        [Test]
        public void LockedForGoodPutsTheOldPackBack()
        {
            var f = new Flaky(99, IntoDest, () => new IOException("locked"));
            var e = Assert.ThrowsAsync<IOException>(() => ReleaseZip.SwapIn(incoming, dest, old, f.Move, Waits));
            Assert.That(e.Message, Is.EqualTo("locked: still locked after 4 tries, the old pack is back in place; try again in a minute"));
            Assert.That(f.Calls, Is.EqualTo(4));
            Assert.That(Build(), Is.EqualTo("b1"), "the old pack is back whole");
            Assert.That(File.Exists(Path.Combine(dest, "meta.json")));
            Assert.That(Directory.Exists(old), Is.False, "no .old left");
        }

        [Test]
        public void AnOldPackLockedForGoodChangesNothing()
        {
            var f = new Flaky(99, ToOld, () => new IOException("held"));
            var e = Assert.ThrowsAsync<IOException>(() => ReleaseZip.SwapIn(incoming, dest, old, f.Move, Waits));
            Assert.That(e.Message, Is.EqualTo("held: still locked after 4 tries, nothing was changed; try again in a minute"));
            Assert.That(Build(), Is.EqualTo("b1"));
            Assert.That(Directory.Exists(old), Is.False);
        }

        [Test]
        public void AnotherErrorIsNotTriedAgain()
        {
            var f = new Flaky(99, IntoDest, () => new DirectoryNotFoundException("gone"));
            var e = Assert.ThrowsAsync<DirectoryNotFoundException>(() => ReleaseZip.SwapIn(incoming, dest, old, f.Move, Waits));
            Assert.That(e.Message, Is.EqualTo("gone"), "passed on as it is");
            Assert.That(f.Calls, Is.EqualTo(1), "tried once");
            Assert.That(Build(), Is.EqualTo("b1"), "the old pack is back");
        }
    }
}
