using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The replay viewer's fixed keys and pad buttons.</summary>
    public sealed class ReplayKeyMapTests
    {
        static DeviceSnapshot Pressed(params DeviceKey[] keys)
        {
            var d = new DeviceSnapshot { HasKeyboard = true };
            foreach (var k in keys) d.SetKey(k, true, true);
            return d;
        }

        [Test]
        public void EachKeyIsItsAction()
        {
            var k = ReplayKeyMap.From(Pressed(DeviceKey.Space, DeviceKey.Up, DeviceKey.Down, DeviceKey.C, DeviceKey.H, DeviceKey.P,
                DeviceKey.Minus, DeviceKey.Equals, DeviceKey.Comma, DeviceKey.Period));
            Assert.IsTrue(k.PlayPause && k.Faster && k.Slower && k.NextCamera && k.Clean && k.Photo);
            Assert.IsTrue(k.ZoomOut && k.ZoomIn && k.Earlier && k.Later);
            var none = ReplayKeyMap.From(Pressed());
            Assert.IsFalse(none.PlayPause || none.Faster || none.Photo || none.Later);
        }

        [Test]
        public void HeldKeysOnlyCountForTheScrub()
        {
            var d = new DeviceSnapshot { HasKeyboard = true };
            d.SetKey(DeviceKey.Space, true, false);
            d.SetKey(DeviceKey.Right, true, false);
            var k = ReplayKeyMap.From(d);
            Assert.IsFalse(k.PlayPause, "held, not pressed this frame");
            Assert.AreEqual(1, k.Scrub);
        }

        [Test]
        public void ThePadsButtonsAndDpadScrub()
        {
            var d = new DeviceSnapshot { HasPad = true };
            foreach (var b in new[] { PAD.A, PAD.RB, PAD.LB, PAD.Y, PAD.X })
                d.SetPad(b, true, true);
            d.SetPad(PAD.LEFT, true, false);
            var k = ReplayKeyMap.From(d);
            Assert.IsTrue(k.PlayPause && k.Faster && k.Slower && k.NextCamera && k.Clean);
            Assert.IsFalse(k.Photo, "the photo has no pad button");
            Assert.AreEqual(-1, k.Scrub);
            d.SetKey(DeviceKey.Right, true, false);
            Assert.AreEqual(0, ReplayKeyMap.From(d).Scrub, "both ways cancel");
        }

        [Test]
        public void TheTakeKeysOnlyWithDebug()
        {
            var d = Pressed(DeviceKey.I, DeviceKey.O, DeviceKey.L);
            var k = ReplayKeyMap.From(d, takeKeys: true);
            Assert.IsTrue(k.MarkIn && k.MarkOut && k.SaveTake);
            var off = ReplayKeyMap.From(d);
            Assert.IsFalse(off.MarkIn || off.MarkOut || off.SaveTake, "without -debug they do nothing");
        }
    }
}
