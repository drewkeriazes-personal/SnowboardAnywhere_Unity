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

        /// <summary>the strong (left) and weak (right) motors for a rider tipped `balance` on a rail</summary>
        (double strong, double weak) OnRail(double balance, JumpMode mode = JumpMode.Real)
        {
            var r = new Rider(null, null) { JumpMode = mode };
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
            r.Rail.Balance = balance;
            _fx.Update(1 / 60.0, new PadFxFrame { rider = r, riding = true, monsterDist = double.PositiveInfinity });
            return (_pad.Strong, _pad.Weak);
        }

        [Test]
        public void ARailBuzzesOnTheSideTheRiderTipsTo()
        {
            Assert.That(OnRail(0), Is.EqualTo((0.0, 0.0)), "centred: quiet");
            var (left, none) = OnRail(-0.8);
            Assert.That((left > 0.2, none), Is.EqualTo((true, 0.0)), "tipping left: the left motor");
            Assert.That(OnRail(-0.5).strong, Is.InRange(0.01, left - 0.05), "less, nearer the middle");
            var (quiet, right) = OnRail(0.8);
            Assert.That((quiet, right > 0.2), Is.EqualTo((0.0, true)), "tipping right: the right motor");
            Assert.That(OnRail(0.8, JumpMode.Arcade), Is.EqualTo((0.0, 0.0)), "Arcade: as ever");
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
