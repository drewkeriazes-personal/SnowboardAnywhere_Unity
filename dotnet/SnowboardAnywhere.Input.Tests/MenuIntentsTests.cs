using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>The menus' input rules: the repeat, the fixed keys and pad buttons as intents, typing, peek, input kind.</summary>
    public sealed class MenuIntentsTests
    {
        readonly List<(Intent intent, bool down)> _out = new List<(Intent, bool)>();

        static DeviceSnapshot Keys(params DeviceKey[] held) => Keys(held, new DeviceKey[0]);

        static DeviceSnapshot Keys(DeviceKey[] held, DeviceKey[] pressed)
        {
            var d = new DeviceSnapshot { HasKeyboard = true };
            foreach (var k in held) d.SetKey(k, true, false);
            foreach (var k in pressed) d.SetKey(k, true, true);
            return d;
        }

        static DeviceSnapshot Pad(int[] held, int[] pressed, float stickX = 0, float stickY = 0)
        {
            var d = new DeviceSnapshot { HasPad = true, StickX = stickX, StickY = stickY };
            foreach (var b in held) d.SetPad(b, true, false);
            foreach (var b in pressed) d.SetPad(b, true, true);
            return d;
        }

        List<(Intent, bool)> Read(MenuIntents m, DeviceSnapshot d, float dt = 0.01f, bool typing = false)
        {
            m.Read(d, dt, typing, _out);
            return _out.Select(x => (x.intent, x.down)).ToList();
        }

        /// <summary>a fresh reader past its first settle (a screen was pushed and nothing was held)</summary>
        static MenuIntents Ready()
        {
            var m = new MenuIntents();
            m.Read(new DeviceSnapshot(), 0.01f, false, new List<(Intent, bool)>());
            return m;
        }

        [Test]
        public void AHeldDirectionStepsAtOnceThenAfterTheDelayThenAtTheRate()
        {
            var m = Ready();
            var up = Keys(DeviceKey.Up);
            Assert.AreEqual(new[] { (Intent.up, true) }, Read(m, up), "the first step at once");
            // 0.35 s delay then 0.11 s, in 0.01 s frames: the second step about 46 frames after the press, then every 11 or so
            // (float sums of 0.01 land a frame either side)
            Assert.That(FramesToStep(m, up), Is.InRange(45, 47), "the repeat starts near 0.46 s");
            Assert.That(FramesToStep(m, up), Is.InRange(10, 12), "then one every 0.11 s");
        }

        int FramesToStep(MenuIntents m, DeviceSnapshot held)
        {
            for (int frame = 1; frame <= 100; frame++)
                if (Read(m, held).Count > 0) return frame;
            return -1;
        }

        [Test]
        public void ANewDirectionStepsAtOnceAndAReleaseResets()
        {
            var m = Ready();
            Read(m, Keys(DeviceKey.Up));
            Assert.AreEqual(new[] { (Intent.down, true) }, Read(m, Keys(DeviceKey.Down)));
            Assert.IsEmpty(Read(m, Keys()));
            Assert.AreEqual(new[] { (Intent.down, true) }, Read(m, Keys(DeviceKey.Down)), "pressed again");
        }

        [Test]
        public void AfterSettleAHeldDirectionWaitsForItsRelease()
        {
            var m = Ready();
            var down = Keys(DeviceKey.Down);
            Read(m, down);
            m.Settle();
            for (int f = 0; f < 100; f++) Assert.IsEmpty(Read(m, down), "held through a screen change");
            Assert.IsEmpty(Read(m, Keys()));
            Assert.AreEqual(new[] { (Intent.down, true) }, Read(m, down));
        }

        [Test]
        public void ThePadsDpadAndStickAreDirections()
        {
            var m = Ready();
            Assert.AreEqual(new[] { (Intent.left, true) }, Read(m, Pad(new[] { PAD.LEFT }, new int[0])));
            Read(m, new DeviceSnapshot { HasPad = true });
            Assert.AreEqual(new[] { (Intent.up, true) }, Read(m, Pad(new int[0], new int[0], stickY: 0.61f)));
            Read(m, new DeviceSnapshot { HasPad = true });
            Assert.IsEmpty(Read(m, Pad(new int[0], new int[0], stickX: 0.6f)), "0.6 is not past");
        }

        [Test]
        public void TheKeysComeInTodaysOrder()
        {
            var m = Ready();
            var d = Keys(new[] { DeviceKey.Down }, new[]
            {
                DeviceKey.Tab, DeviceKey.Enter, DeviceKey.Escape, DeviceKey.Q, DeviceKey.E, DeviceKey.R, DeviceKey.B, DeviceKey.V,
            });
            Assert.AreEqual(new[]
            {
                (Intent.down, true), (Intent.next, true), (Intent.select, true), (Intent.back, true), (Intent.prevCat, true),
                (Intent.nextCat, true), (Intent.reset, true), (Intent.discipline, true), (Intent.peek, true),
            }, Read(m, d));
        }

        [Test]
        public void ShiftTabStepsBackAndSpaceOrNumpadEnterSelect()
        {
            var m = Ready();
            Assert.AreEqual(new[] { (Intent.prev, true) }, Read(m, Keys(new[] { DeviceKey.Shift }, new[] { DeviceKey.Tab })));
            Assert.AreEqual(new[] { (Intent.select, true) }, Read(m, Keys(new DeviceKey[0], new[] { DeviceKey.Space })));
            Assert.AreEqual(new[] { (Intent.select, true) }, Read(m, Keys(new DeviceKey[0], new[] { DeviceKey.NumpadEnter })));
        }

        [Test]
        public void WhileTypingOnlyUpDownTabEnterAndEscAreMenuKeys()
        {
            var m = Ready();
            var typed = Keys(new[] { DeviceKey.Left, DeviceKey.V }, new[]
            {
                DeviceKey.Space, DeviceKey.Q, DeviceKey.E, DeviceKey.R, DeviceKey.B,
            });
            Assert.IsEmpty(Read(m, typed, typing: true));
            Assert.AreEqual(new[] { (Intent.up, true) }, Read(m, Keys(DeviceKey.Up), typing: true));
            var keys = Keys(new DeviceKey[0], new[] { DeviceKey.Tab, DeviceKey.Enter, DeviceKey.Escape });
            Read(m, Keys(), typing: true);
            Assert.AreEqual(new[] { (Intent.next, true), (Intent.select, true), (Intent.back, true) }, Read(m, keys, typing: true));
        }

        [Test]
        public void ThePadsButtonsAreIntentsAndWestIsResetThenDiscipline()
        {
            var m = Ready();
            var d = Pad(new int[0], new[]
            {
                PAD.A, PAD.B, PAD.LB, PAD.RB, PAD.X,
            });
            Assert.AreEqual(new[]
            {
                (Intent.select, true), (Intent.back, true), (Intent.prevCat, true), (Intent.nextCat, true), (Intent.reset, true),
                (Intent.discipline, true),
            }, Read(m, d));
        }

        [Test]
        public void DeleteAndR3PutBackOncePerPressAndNotWhileTyping()
        {
            var m = Ready();
            var none = new DeviceKey[0];
            Assert.AreEqual(new[] { (Intent.putBack, true) }, Read(m, Keys(none, new[] { DeviceKey.Delete })));
            Assert.IsEmpty(Read(m, Keys(DeviceKey.Delete)), "held");
            Assert.IsEmpty(Read(m, Keys(none, new[] { DeviceKey.Delete }), typing: true), "Delete edits the search");
            Assert.AreEqual(new[] { (Intent.putBack, true) }, Read(m, Pad(new int[0], new[] { PAD.R3 })));
        }

        [Test]
        public void PeekIsSentOnlyWhenItChanges()
        {
            var m = Ready();
            var north = Pad(new[] { PAD.Y }, new int[0]);
            Assert.AreEqual(new[] { (Intent.peek, true) }, Read(m, north));
            Assert.IsEmpty(Read(m, north), "held");
            m.Settle();
            Assert.IsEmpty(Read(m, north), "a screen change sends no new down");
            Assert.AreEqual(new[] { (Intent.peek, false) }, Read(m, new DeviceSnapshot { HasPad = true }), "the release, once");
            Assert.IsEmpty(Read(m, new DeviceSnapshot { HasPad = true }));
        }

        [Test]
        public void AMissingDeviceReadsAsNothing()
        {
            var m = Ready();
            var d = new DeviceSnapshot();
            d.SetKey(DeviceKey.Enter, true, true);
            d.SetPad(PAD.A, true, true);
            Assert.IsEmpty(Read(m, d), "neither device is there");
            Assert.IsFalse(m.TrackKind(d));
        }

        [Test]
        public void TheInputKindFollowsTheLastDeviceAndThePadWinsAFrame()
        {
            var m = new MenuIntents();
            Assert.IsFalse(m.LastWasPad);
            Assert.IsTrue(m.TrackKind(Pad(new int[0], new[] { PAD.A })), "changed");
            Assert.IsTrue(m.LastWasPad);
            Assert.IsFalse(m.TrackKind(Pad(new int[0], new int[0], stickX: 0.5f, stickY: 0.5f)), "unchanged");
            Assert.IsTrue(m.TrackKind(new DeviceSnapshot { HasKeyboard = true, AnyKeyPressed = true }));
            Assert.IsFalse(m.LastWasPad);
            Assert.IsFalse(m.TrackKind(Pad(new int[0], new int[0], stickX: 0.59f)), "a stick at 0.59 is not past 0.36 squared");
            Assert.IsTrue(m.TrackKind(Pad(new int[0], new int[0], stickX: 0.61f)), "past it is");
            var both = new DeviceSnapshot { HasKeyboard = true, AnyKeyPressed = true, HasPad = true, DpadMoved = true };
            m.TrackKind(new DeviceSnapshot { HasKeyboard = true, AnyKeyPressed = true });
            Assert.IsTrue(m.TrackKind(both));
            Assert.IsTrue(m.LastWasPad, "a key and the pad in one frame: the pad");
        }
    }
}
