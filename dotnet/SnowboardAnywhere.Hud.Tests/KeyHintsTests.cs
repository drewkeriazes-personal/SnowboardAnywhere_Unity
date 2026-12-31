using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// The corner key hints (TS ui/KeyHints.ts) on TS's default keys and a PlayStation pad: each state's own line, the
    /// order the states win in, and the strap key's segment by a lift.
    /// </summary>
    public class KeyHintsTests
    {
        /// <summary>TS's default layout (Settings.DEFAULT_KEYS) and pad map (DEFAULT_PAD), keys marked [..] to show where K marks</summary>
        internal sealed class Defaults : IKeyLabels
        {
            public bool Pad;
            public bool StrapBound = true;
            static string Kb(string a) => a switch
            {
                "left" => "A / ←", "right" => "D / →", "tuck" => "W / ↑", "brake" => "S / ↓", "jump" => "Space",
                    "grab" => "Shift / R Shift",
                "pressNose" => "Q", "pressTail" => "Z", "skate" => "X", "lift" => "E", "glance" => "G", "look" => "Alt / Right mouse",
                "camera" => "C", "map" => "M", "restart" => "R", "boost" => "F", "acrossLeft" => "1", "acrossRight" => "3", _ => "",
            };
            static string Pd(string a) => a switch
            {
                "tuck" => "R2", "brake" => "L2", "jump" => "✕", "grab" => "□", "lift" => "△", "glance" => "R3",
                    "camera" => "D-pad ↑", "boost" => "L3", "acrossLeft" => "L2",
                    "acrossRight" => "R2", _ => "",
            };
            public string PadKey(string a) => a == "board" ? (Pad && StrapBound ? "○" : "") : Pad ? Pd(a) : "";
            public string Keys(string a) => a == "board" ? (StrapBound ? "B" : "") : Kb(a);
            public string K(string a) => $"[{(PadKey(a) is var p && p.Length > 0 ? p : Keys(a))}]";
            public string K1(string a) => Kb(a).Split(' ')[0];
            public string Pg(int b) => b == 9 ? "[Options]" : "[?]";
            public string Stick(char side) => side == 'L' ? "[L stick]" : "[R stick]";
        }

        static readonly HintState Riding = new HintState { OnGround = true };

        [Test]
        public void RidingKeyboard()
        {
            Assert.AreEqual(
                "[A / ←] [D / →] steer · [W / ↑] tuck · [S / ↓] brake · hold [Space] jump (+ [A / ←] [D / →] winds up a spin; "
                + "+ W / S nollie / ollie, loads a flip, then W / S balance; + press: cancel) · "
                + "[Shift / R Shift] squat (+ steer: hard carve) · "
                + "[Q] [Z] press (W / S balance) · hold [X] skate (back foot out)\n"
                + "[E] interact · hold [G] look behind · [C] camera · [M] map · hold [R] restart · Esc pause",
                KeyHints.Text(new Defaults(), false, Riding));
        }

        [Test]
        public void RidingPad()
        {
            StringAssert.StartsWith("[L stick] steer · [R2] tuck · [L2] brake · hold [✕] jump (+ [L stick] winds up a spin; "
                + "+ [L stick] up / down nollie / ollie, loads a flip, then [L stick] balance; + press: cancel)",
                KeyHints.Text(new Defaults { Pad = true }, true, Riding));
            StringAssert.EndsWith("\n[△] interact · hold [R3] look behind · [D-pad ↑] camera · [M] map · [Options] pause",
                KeyHints.Text(new Defaults { Pad = true }, true, Riding));
        }

        [Test]
        public void TheTriggersThatSwingAreNamedSo()
        {
            string pad = KeyHints.Text(new Defaults { Pad = true }, true, new HintState { OnGround = true, Swings = true });
            StringAssert.StartsWith("[L stick] steer · [L stick] up downhill · [L2] + [R2] tuck · [L2] [R2] swing the board: check, stop · hold [✕] jump", pad);
            StringAssert.Contains("[Q] [Z] press (+ swing: butter)", pad);
            StringAssert.Contains("+ [Q] / [Z] loads a front / back flip, then [L stick] balance)", pad);
            string keys = KeyHints.Text(new Defaults(), false, new HintState { OnGround = true, Swings = true });
            StringAssert.Contains("[W / ↑] tuck · [1] [3] swing the board: check, stop · hold [Space]", keys);
            StringAssert.Contains("[Q] [Z] press (+ swing: butter)", keys);
            StringAssert.Contains("hold [X] skate (back foot out; + [1] [3]: spin the board, S leans him back onto his edge)\n", keys);
            StringAssert.Contains("+ [L2] [R2]: spin the board, [L stick] back leans him back onto his edge)\n", pad);
            StringAssert.StartsWith("[L stick] or [L2] [R2] spin · [Q] front flip · [Z] backflip · [□] grab (load a flip with the jump, or it only tips you)",
                KeyHints.Text(new Defaults { Pad = true }, true, new HintState { Swings = true }));
            StringAssert.Contains("[□] grab, hold it to soak the landing (",
                KeyHints.Text(new Defaults { Pad = true }, true, new HintState { Swings = true, Soaks = true }));
        }

        [Test]
        public void ARailSaysHowToRideIt()
        {
            var p = new Defaults { Pad = true };
            Assert.AreEqual("[✕] let go: 50-50 · then hold [L2] or [R2] to turn, let go across: boardslide",
                KeyHints.Text(p, true, new HintState { OnGround = true, RailAhead = true }));
            Assert.AreEqual(KeyHints.Text(p, true, new HintState { OnGround = true, RailAhead = true }), KeyHints.Text(p, true, new HintState { RailAhead = true }), "in the hop too");
            Assert.AreEqual("[A / ←] [D / →] balance · hold [1] [3] turn left / right, let go: stay there · off the end straight or switch · [Q] [Z] press · hold [Space] and let go: pop",
                KeyHints.Text(new Defaults(), false, new HintState { OnGround = true, OnRail = true }));
        }

        [Test]
        public void EachStateHasItsLine()
        {
            var k = new Defaults();
            Assert.AreEqual("[E] skip · [W / ↑] hold for 5x · [G] look behind · [Alt / Right mouse] look around",
                KeyHints.Text(k, false, new HintState { OnLift = true }));
            Assert.AreEqual("[F] boost · [G] look behind · [Space] jump",
                KeyHints.Text(k, false, new HintState { OutrunRunning = true, OnGround = true }));
            Assert.AreEqual("WASD walk · [Shift / R Shift] sprint · [Space] jump / climb · [E] strap in · [G] look behind",
                KeyHints.Text(k, false, new HintState { OnFoot = true, OnGround = true }));
            Assert.AreEqual("[A / ←] [D / →] spin · [W / ↑] front flip · [S / ↓] backflip · [Shift / R Shift] grab (set up on the snow: the full trick)",
                KeyHints.Text(k, false, new HintState()));
            Assert.AreEqual("[E] ride the lift · [B] unstrap · [S / ↓] brake",
                KeyHints.Text(k, false, new HintState { OnGround = true, LiftNearby = true }));
            var p = new Defaults { Pad = true };
            Assert.AreEqual("[△] skip · [R2] hold for 5x · [R3] look behind · [R stick] look around",
                KeyHints.Text(p, true, new HintState { OnLift = true }));
            Assert.AreEqual("[L stick] walk · [□] sprint · [✕] jump / climb · [△] strap in · [R3] look behind",
                KeyHints.Text(p, true, new HintState { OnFoot = true, OnGround = true }));
            Assert.AreEqual("[L stick] spin · [R2] front flip · [L2] backflip · [□] grab (set up on the snow: the full trick)", KeyHints.Text(p, true, new HintState()));
            Assert.AreEqual("[△] ride the lift · [○] unstrap · [L2] brake",
                KeyHints.Text(p, true, new HintState { OnGround = true, LiftNearby = true }));
        }

        /// <summary>TS's order: a lift beats Outrun, Outrun beats on foot, on foot beats the air, the air beats a lift near</summary>
        [Test]
        public void TheStatesWinInTsOrder()
        {
            var k = new Defaults();
            var all = new HintState { OnLift = true, OutrunRunning = true, OnFoot = true, LiftNearby = true };
            StringAssert.StartsWith("[E] skip", KeyHints.Text(k, false, all));
            all.OnLift = false;
            StringAssert.StartsWith("[F] boost", KeyHints.Text(k, false, all));
            all.OutrunRunning = false;
            StringAssert.Contains("walk", KeyHints.Text(k, false, all));
            all.OnFoot = false;
            StringAssert.Contains("spin", KeyHints.Text(k, false, all));
            all.OnGround = true;
            StringAssert.StartsWith("[E] ride the lift", KeyHints.Text(k, false, all));
        }

        /// <summary>the unstrap shows only when the strap key is bound to a key or button</summary>
        [Test]
        public void TheStrapSegmentNeedsABoundKey()
        {
            var near = new HintState { OnGround = true, LiftNearby = true };
            Assert.AreEqual("[E] ride the lift · [B] unstrap · [S / ↓] brake", KeyHints.Text(new Defaults(), false, near));
            Assert.AreEqual("[E] ride the lift · [S / ↓] brake",
                KeyHints.Text(new Defaults { StrapBound = false }, false, near), "nothing bound");
        }

        [Test]
        public void TheNoteSitsBoldAboveTheHints()
        {
            Assert.AreEqual("<b>New default key layout available: Settings > Controls > Reset keys</b>\nhints",
                KeyHints.WithNote(KeyHints.KeysNote, "hints"));
            Assert.AreEqual("hints", KeyHints.WithNote("", "hints"));
        }
    }
}
