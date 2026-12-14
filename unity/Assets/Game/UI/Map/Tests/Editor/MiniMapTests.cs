using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI.Map.Tests
{
    /// <summary>
    /// The minimap's frame round the rider on Vail's map (TS ResortMap.drawMini): 900 m to the rim, north up, marks past
    /// the rim pinned 8 px in, at most 4 lift names, and a redraw every 50 ms. Edit mode, with packs/vail.
    /// </summary>
    public sealed class MiniMapTests
    {
        static PackReader pack;
        MiniMap mini;

        [OneTimeSetUp]
        public void Load()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack in {dir} (set SBA_PACKS)");
            pack = PackReader.Load(dir);
        }

        [SetUp]
        public void Make() => mini = new MiniMap(new MapRaster(pack), pack.Features, _ => false);

        static MiniMarks At(double x, double y) => new MiniMarks { X = x, Y = y };

        /// <summary>the pack's start, at Vail's base among the lifts</summary>
        static (double x, double y) Base() => (pack.Meta.StartX, pack.Meta.StartY);

        [Test]
        public void NorthUpAndNineHundredMetresToTheRim()
        {
            var (x, y) = Base();
            mini.Draw(At(x, y), 0);
            var c = new Vector2(MiniMap.Size / 2, MiniMap.Size / 2);
            Assert.That(Vector2.Distance(mini.ToScreen(x, y), c), Is.LessThan(0.01f), "the rider in the middle");
            var east = mini.ToScreen(x + MiniMap.Radius, y);
            Assert.AreEqual(MiniMap.Size, east.x, 0.6, "900 m east is the rim");
            Assert.AreEqual(c.y, east.y, 0.6);
            var north = mini.ToScreen(x, y + MiniMap.Radius / 2);
            Assert.AreEqual(MiniMap.Size / 4, north.y, 0.6, "north is up");
        }

        [Test]
        public void MarksPastTheRimPinToIt()
        {
            var c = new Vector2(MiniMap.Size / 2, MiniMap.Size / 2);
            var inside = c + new Vector2(30, -40);
            Assert.AreEqual(inside, MiniMap.PinToRim(inside), "inside: where it is");
            var far = MiniMap.PinToRim(c + new Vector2(3000, 0));
            Assert.AreEqual(MiniMap.Size - 8, far.x, 1e-3, "east, 8 px in from the rim");
            Assert.AreEqual(c.y, far.y, 1e-3);
            var diag = MiniMap.PinToRim(c + new Vector2(-500, -500));
            Assert.AreEqual(MiniMap.Size / 2 - 8, Vector2.Distance(diag, c), 1e-3, "on the rim in its direction");
            Assert.Less(diag.x, c.x);
            Assert.Less(diag.y, c.y);
        }

        [Test]
        public void RedrawsEveryFiftyMilliseconds()
        {
            var (x, y) = Base();
            mini.Frame(At(x, y), 10);
            Assert.True(mini.Shown);
            mini.Frame(At(x + 5, y), 10.03);
            Assert.AreEqual(x, mini.Marks.X, "30 ms on: still the last drawing");
            mini.Frame(At(x + 5, y), 10.05);
            Assert.AreEqual(x + 5, mini.Marks.X, "50 ms on: redrawn");
            mini.Frame(At(x + 9, y), 3);
            Assert.AreEqual(x + 9, mini.Marks.X, "a clock that went back redraws at once");
            mini.Hide();
            Assert.False(mini.Shown);
        }

        /// <summary>round every lift's middle, Vail's base areas among them, never more than 4 names, and 4 where it is busy</summary>
        [Test]
        public void NeverMoreThanFourNames()
        {
            int most = 0;
            foreach (var l in pack.Features.Lifts)
            {
                if (l.Stations == null || l.Stations.Length < 2) continue;
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1];
                mini.Draw(At((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), 0);
                Assert.That(mini.Names, Is.LessThanOrEqualTo(4), l.Name);
                most = System.Math.Max(most, mini.Names);
            }
            Assert.AreEqual(4, most, "the cap is reached somewhere");
        }

        [Test]
        public void AtMostFourLiftNamesInsideTheCircle()
        {
            // by a lift's middle, where its name goes
            var lift = pack.Features.Lifts.First(l => !string.IsNullOrEmpty(l.Name) && l.Stations?.Length >= 2 && l.Type != "magic_carpet");
            double[] a = lift.Stations[0], b = lift.Stations[lift.Stations.Length - 1];
            mini.Draw(At((a[0] + b[0]) / 2 - 30, (a[1] + b[1]) / 2), 0);
            Assert.That(mini.Names, Is.InRange(1, 4), "the nearest lift names");
        }
    }
}
