using System;
using NUnit.Framework;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.DualSense.Tests
{
    /// <summary>
    /// PadFeedback.OnTrial and OnOutrun: the news TS PadFeedback.listen turns into rumble (a trial start, checkpoint or
    /// finish; an Outrun footfall), read off a still rider in the air so nothing but the news rumbles.
    /// </summary>
    public class PadEventTests
    {
        sealed class Recorder : IPadOutput
        {
            public double Strong, Weak;
            public byte[] Light;
            public bool Connected => true;
            public bool Live => true;
            public void SetRumble(double s, double w) { Strong = s; Weak = w; }
            public void SetLight(byte[] rgb) => Light = (byte[])rgb.Clone();
            public void SetTriggers(byte[] l, byte[] r) { }
            public void Flush() { }
        }

        Recorder _pad;
        PadFeedback _fx;

        [SetUp]
        public void Fresh()
        {
            _pad = new Recorder();
            _fx = new PadFeedback { pad = _pad, strength = 1 };
        }

        void Frame() =>
            _fx.Update(1 / 60.0, new PadFxFrame { rider = new Rider(null, null), riding = true, monsterDist = double.PositiveInfinity });

        /// <summary>frames of the next half second with the lightbar green (the flash blinks 8 times a second)</summary>
        int GreenFrames()
        {
            int n = 0;
            for (int i = 0; i < 30; i++)
            {
                Frame();
                if (_pad.Light[0] == 20 && _pad.Light[1] == 255 && _pad.Light[2] == 60) n++;
            }
            return n;
        }

        /// <summary>the most and the least of the heavy (left) and light (right) motors over a second and a half of a balance
        /// held</summary>
        (double strong, double weak, double rest, int beats) Tipped(Action<Rider> set, bool riding = true)
        {
            var r = new Rider(null, null);
            r.Speed = 8; r.OnGround = true; r.Surface.Groomed = 1;
            set(r);
            _fx.Stop();
            double strong = 0, weak = 0, rest = 1, was = 0, rose = 0; int beats = 0;
            for (int i = 0; i < 90; i++)
            {
                _fx.Update(1 / 60.0, new PadFxFrame { rider = r, riding = riding, monsterDist = double.PositiveInfinity });
                double all = _pad.Strong + _pad.Weak;
                if (i < 10) { was = all; continue; } // a press's own first pulse is over
                (strong, weak, rest) = (Math.Max(strong, _pad.Strong), Math.Max(weak, _pad.Weak), Math.Min(rest, all));
                if (all < was && rose > 0) beats++;
                rose = all - was; was = all;
            }
            return (strong, weak, rest, beats);
        }

        static Action<Rider> Rail(double balance, JumpMode mode = JumpMode.Real) => r =>
        {
            r.JumpMode = mode; r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0); r.Rail.Balance = balance;
        };
        /// <summary>`up` m over the flat and dropping, straight-legged or not</summary>
        static Rider Dropping(double up, bool squat, JumpMode mode = JumpMode.Real)
        {
            var r = new Rider(new PlaneGround(0), null) { JumpMode = mode };
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateNever);
            r.Z = up;
            r.Update(Tuning.Step, new Input { Squat = squat });
            return r;
        }

        [Test]
        public void ComingDownTooHardOnStraightLegsBeatsInBothHands()
        {
            double Most(Rider r, bool riding = true)
            {
                _fx.Stop();
                double most = 0;
                for (int i = 0; i < 20; i++)
                {
                    _fx.Update(1 / 60.0, new PadFxFrame { rider = r, riding = riding, monsterDist = double.PositiveInfinity });
                    if (i == 0) most = Math.Min(_pad.Strong, _pad.Weak);
                }
                return most;
            }
            Assert.That(Most(Dropping(3, false)), Is.GreaterThan(0.2), "at once, both");
            Assert.That(Most(Dropping(3, true)), Is.Zero, "legs bent");
            Assert.That(Most(Dropping(1, false)), Is.Zero, "a small one");
            Assert.That(Most(Dropping(3, false, JumpMode.Arcade)), Is.Zero);
            Assert.That(Most(Dropping(3, false), riding: false), Is.Zero);
        }

        static Action<Rider> Press(double balance, double end) => r => { r.Pressing = true; r.PressDir = end; r.PressBalance = balance; };

        [Test]
        public void ItBeatsQuickerAndHarderAsTheBalanceGoesAndLeansToThatSide()
        {
            Assert.That(Tipped(Rail(0)).strong + Tipped(Rail(0.2)).weak, Is.EqualTo(0), "green: quiet");
            var amber = Tipped(Rail(-0.42)); var red = Tipped(Rail(-0.9)); var right = Tipped(Rail(0.9));
            Assert.That(amber.strong, Is.InRange(0.03, 0.2), "light");
            Assert.That(red.strong, Is.GreaterThan(2 * amber.strong));
            Assert.That(red.beats, Is.GreaterThan(2 * amber.beats));
            Assert.That(red.rest, Is.GreaterThan(amber.strong), "it does not let go in the red");
            Assert.That(red.weak, Is.InRange(0.05, 0.6 * red.strong), "left: the left hand leads");
            Assert.That(right.strong, Is.InRange(0.05, 0.6 * right.weak), "right: the right hand");
            Assert.That(Tipped(Rail(-0.9, JumpMode.Arcade)).strong, Is.EqualTo(0), "Arcade: as ever");
            Assert.That(Tipped(Rail(-0.9), riding: false).strong, Is.EqualTo(0));
            Assert.That(Tipped(Rail(double.NaN)).weak, Is.EqualTo(0));
        }

        [Test]
        public void TheEndOfAPressThatCatchesIsTheHeavyOne([Values(-1, 1)] int end)
        {
            var catches = Tipped(Press(0.9 * end, end)); var drops = Tipped(Press(-0.9 * end, end));
            Assert.That(catches.strong, Is.GreaterThan(0.5).And.GreaterThan(2 * catches.weak));
            Assert.That(drops.weak, Is.GreaterThan(2 * drops.strong));
            Assert.That(drops.weak, Is.LessThan(catches.strong - 0.1), "less to lose");
            var held = Tipped(Press(0, end));
            Assert.That((held.strong, held.weak > 0), Is.EqualTo((0.0, true)), "a hum, all well");
            _fx.strength = 0;
            Assert.That(Tipped(Press(0.9 * end, end)).strong, Is.EqualTo(0), "Vibration off");
        }

        [TestCase(JumpMode.Real, true, 1)]
        [TestCase(JumpMode.Real, false, 0)]
        [TestCase(JumpMode.Arcade, true, 0)]
        public void TheBoardStoppingSquareOnARailTicksOnce(JumpMode mode, bool asked, int ticks)
        {
            var r = new Rider(null, null) { JumpMode = mode };
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
            r.Rail.Asked = asked;
            int n = 0;
            double was = 0;
            for (int i = 0; i < 60; i++)
            {
                r.BrakeAmt = Math.Min(1, i / 10.0);
                _fx.Update(1 / 60.0, new PadFxFrame { rider = r, riding = true, monsterDist = double.PositiveInfinity });
                if (_pad.Weak > 0 && was == 0) { n++; Assert.That(i, Is.EqualTo(10), "as it stops"); }
                was = _pad.Weak;
            }
            Assert.That((n, was), Is.EqualTo((ticks, 0.0)), "and quiet again");
        }

        [TestCase(TrialEventKind.start), TestCase(TrialEventKind.split)]
        public void StartAndCheckpointTick(TrialEventKind kind)
        {
            _fx.OnTrial(new TrialEvent { kind = kind });
            Frame();
            Assert.That((_pad.Strong, _pad.Weak), Is.EqualTo((0.0, 0.55)));
        }

        [TestCase(TrialEventKind.armed), TestCase(TrialEventKind.cancel)]
        public void ArmedAndCancelAreQuiet(TrialEventKind kind)
        {
            _fx.OnTrial(new TrialEvent { kind = kind });
            Frame();
            Assert.That((_pad.Strong, _pad.Weak), Is.EqualTo((0.0, 0.0)));
        }

        [Test]
        public void ABestFinishFlashesGreen()
        {
            _fx.OnTrial(new TrialEvent { kind = TrialEventKind.finish, isBest = true });
            Frame();
            Assert.That((_pad.Strong, _pad.Weak), Is.EqualTo((0.2, 0.7)), "the finish thump");
            Assert.That(GreenFrames(), Is.GreaterThan(0), "a best flashes the lightbar green");
        }

        [Test]
        public void AFinishWithoutABestDoesNotFlash()
        {
            _fx.OnTrial(new TrialEvent { kind = TrialEventKind.finish });
            Assert.That(GreenFrames(), Is.EqualTo(0));
        }

        [Test]
        public void ANearFootfallThumps()
        {
            _fx.OnOutrun(new OutrunEvent { kind = OutrunEventKind.footfall, m = new MonsterState { dist = 30 } });
            Frame();
            double k = 1 - 30 / 120.0;
            Assert.That(_pad.Strong, Is.EqualTo(0.15 + 0.85 * k * k).Within(1e-12));
            Assert.That(_pad.Weak, Is.EqualTo(0.1 * k).Within(1e-12));
        }

        [Test]
        public void FarFootfallsNoMonsterAndOtherNewsAreQuiet()
        {
            _fx.OnOutrun(new OutrunEvent { kind = OutrunEventKind.footfall, m = new MonsterState { dist = 120 } });
            _fx.OnOutrun(new OutrunEvent { kind = OutrunEventKind.footfall });
            _fx.OnOutrun(new OutrunEvent { kind = OutrunEventKind.roar, m = new MonsterState { dist = 5 } });
            Frame();
            Assert.That((_pad.Strong, _pad.Weak), Is.EqualTo((0.0, 0.0)));
        }
    }
}
