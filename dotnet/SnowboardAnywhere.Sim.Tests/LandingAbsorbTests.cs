using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// What a landing on the hill asks of a Realistic rider: legs bent for a big one, the board near his travel after a spin. The
    /// ride's own steps drop him onto exact planes.
    /// </summary>
    public class LandingAbsorbTests
    {
        sealed class Down
        {
            public Landing L;
            public FallReason? Fell;
            /// <summary>the trick named as he lands</summary>
            public string Trick;
            /// <summary>his speed over the snow after the landing's cost, over the speed before it</summary>
            public double Kept;
            public Rider R;
        }

        /// <summary>
        /// Dropped `up` m onto the ground at 8 m/s, the board `turn` degrees round, by a spin or (not `spun`) as he left the snow;
        /// `hands` rides the air.
        /// </summary>
        static Down Drop(double up, double turn = 0, Action<Rider, Input> hands = null, bool spun = true, LandTune tune = null,
            JumpMode mode = JumpMode.Real, double flip = 0, IGround ground = null, double climb = 0)
        {
            var r = new Rider(ground ?? new PlaneGround(0), null) { PressMode = PressMode.Off, JumpMode = mode, LandKnobs = tune };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateNever);
            r.Z = r.Pack.groundHeight(0, 0) + up; r.Vy = 8; r.Vz = climb;
            r.Heading += turn * D; if (spun) r.Spin = turn * D;
            r.Flip = flip * D;
            return Fall(r, hands);
        }

        static Down Fall(Rider r, Action<Rider, Input> hands = null)
        {
            var d = new Down { R = r };
            bool down = false;
            double had = 0;
            r.Landed += l => { if (!down) { d.L = l; had = Geom2D.Length(r.Vx, r.Vy); } down = true; };
            r.Fell += why => d.Fell ??= why;
            r.TrickLanded += n => d.Trick ??= n;
            var input = new Input();
            for (int i = 0; i < 600 && !down; i++) { hands?.Invoke(r, input); r.Update(DT, input); }
            Assert.That(down, "landed");
            d.Kept = Geom2D.Length(r.Vx, r.Vy) / had;
            return d;
        }

        static void Soak(Rider r, Input input) => input.Squat = true;

        [Test]
        public void TheSameThreeMetreDropIsAFallOnStraightLegsAndRiddenAwayInASquat()
        {
            Down stiff = Drop(3), soaked = Drop(3, hands: Soak);
            Assert.That((stiff.L.Quality, stiff.L.Fault), Is.EqualTo((LandingQuality.Crash, LandingFault.Hard)));
            Assert.That(stiff.Fell, Is.EqualTo(FallReason.Crash));
            Assert.That((soaked.L.Quality, soaked.L.Fault), Is.EqualTo((LandingQuality.Clean, LandingFault.None)));
            Assert.That(soaked.Fell, Is.Null);
            Assert.That(stiff.L.Impact, Is.EqualTo(Math.Sqrt(2 * Tuning.G * 3)).Within(0.1));
        }

        [TestCase(1.5, LandingQuality.Clean)]
        [TestCase(2.5, LandingQuality.Sketchy)]
        [TestCase(4, LandingQuality.Crash)]
        public void StraightLegsTakeALittle(double up, LandingQuality want) => Assert.That(Drop(up).L.Quality, Is.EqualTo(want));

        [TestCase(9, LandingQuality.Clean)]
        [TestCase(12, LandingQuality.Sketchy)]
        [TestCase(15, LandingQuality.Crash)]
        public void ASoakHasItsLimit(double up, LandingQuality want) => Assert.That(Drop(up, hands: Soak).L.Quality, Is.EqualTo(want));

        /// <summary>what counts is the speed into the snow: the same 3 m down a slope is less of it</summary>
        [Test]
        public void ASlopeTakesTheDropFromHisLegs()
        {
            var d = Drop(3, ground: new PlaneGround(20), climb: -8 * Math.Tan(20 * D));
            Assert.That(d.L.Quality, Is.EqualTo(LandingQuality.Sketchy), $"{f(d.L.Impact, 1)} m/s");
        }

        [Test]
        public void TheSquatCountsInTheAirJustBeforeTheSnow()
        {
            // 0.78 s of air
            Assert.That(Drop(3, hands: (r, i) => i.Squat = r.AirTime > 0.68).L.Quality, Is.EqualTo(LandingQuality.Clean), "a third of a soak");
            var late = Drop(3, hands: (r, i) => i.Squat = r.AirTime > 0.77);
            Assert.That((late.L.Quality, late.L.Fault), Is.EqualTo((LandingQuality.Sketchy, LandingFault.LateGrab)));
            var worse = Drop(5, hands: (r, i) => i.Squat = r.AirTime > 0.98);
            Assert.That((worse.L.Quality, worse.L.Fault), Is.EqualTo((LandingQuality.Crash, LandingFault.LateGrab)));
            var early = Drop(3, hands: (r, i) => i.Squat = r.AirTime < 0.4);
            Assert.That((early.L.Quality, early.L.Fault), Is.EqualTo((LandingQuality.Crash, LandingFault.Hard)), "gone again by the snow");
        }

        [Test]
        public void OnTheSnowASquatSoaksNothing([Values] bool reset)
        {
            var r = brakeStart(0, 8);
            for (int i = 0; i < 60; i++) r.Update(DT, new Input { Squat = true });
            Assert.That((r.Absorb, r.Soaking), Is.EqualTo((0.0, false)));
            r = Drop(3, hands: Soak).R;
            Assert.That(r.Absorb, Is.EqualTo(1));
            if (reset) r.Reset(0, 0, 0); else r.LeaveSnow(Tuning.LateNever);
            Assert.That(r.Absorb, Is.Zero, "nor does the last air's count in the next");
        }

        [Test]
        public void ASoakKeepsSpeedAndSoftensTheJolt()
        {
            Down stiff = Drop(2), soaked = Drop(2, hands: Soak);
            Assert.That(1 - soaked.Kept, Is.EqualTo((1 - stiff.Kept) / 2).Within(1e-9));
            Assert.That(soaked.R.LandingShock, Is.EqualTo(stiff.R.LandingShock / 2).Within(1e-9));
        }

        [Test]
        public void OnlyABigSoakedLandingSinksDeep()
        {
            Assert.That(Drop(3).R.LandingSoak, Is.Zero, "straight legs");
            Assert.That(Drop(0.5, hands: Soak).R.LandingSoak, Is.Zero, "a small one is quiet");
            var deep = Drop(5, hands: Soak).R;
            Assert.That(deep.LandingSoak, Is.GreaterThan(0.8));
            Assert.That(Drop(3, hands: Soak).R.LandingSoak, Is.InRange(0.3, deep.LandingSoak - 0.1));
            deep.Reset(0, 0, 0);
            Assert.That(deep.LandingSoak, Is.Zero);
        }

        // ---- the rotation left

        [TestCase(10, LandingQuality.Clean, LandingFault.None)]
        [TestCase(-15, LandingQuality.Clean, LandingFault.None)]
        [TestCase(45, LandingQuality.Sketchy, LandingFault.OverRotated)]
        [TestCase(-45, LandingQuality.Sketchy, LandingFault.OverRotated)]
        [TestCase(140, LandingQuality.Sketchy, LandingFault.UnderRotated)]
        [TestCase(330, LandingQuality.Sketchy, LandingFault.UnderRotated)]
        [TestCase(110, LandingQuality.Crash, LandingFault.UnderRotated)]
        [TestCase(250, LandingQuality.Crash, LandingFault.OverRotated)]
        public void TheAngleLeftAfterASpin(double turn, LandingQuality quality, LandingFault fault)
        {
            var d = Drop(2, turn);
            Assert.That((d.L.Quality, d.L.Fault), Is.EqualTo((quality, fault)));
            Assert.That(d.L.Off, Is.EqualTo(Math.Abs(Math.IEEERemainder(turn, 180))).Within(0.5));
            Assert.That(d.Fell, Is.EqualTo(quality == LandingQuality.Crash ? FallReason.Catch : (FallReason?)null));
        }

        [Test]
        public void ACatchThrowsHimOverTheEdgeThatLeads([Values(70, -70, 110, -110)] int turn)
        {
            double told = 0;
            bool listens = false;
            var d = Drop(2, turn, (r, i) =>
            {
                if (!listens) r.Fell += _ => told = r.CatchSide; // the news of the fall names the edge, before he is turned round
                listens = true;
            });
            Assert.That(told, Is.EqualTo(-Math.Sign(turn)), "his nose to the right, he slides toward his left edge");
            Assert.That(d.R.Switch, Is.EqualTo(Math.Abs(turn) > 90));
            double now = d.R.Switch ? -told : told;
            Assert.That((d.R.CrashSide, d.R.CatchSide), Is.EqualTo((now, now)), "the same edge, turned round with him");
            Assert.That(d.R.LastHit, Is.EqualTo("catch"));
            Assert.That(Math.Abs(angle(d.R.Heading)), Is.EqualTo(70).Within(0.5), "he goes down across, not snapped straight");
        }

        [Test]
        public void TheFurtherOffTheMoreItCosts()
        {
            double last = Drop(1.4).Kept;
            Assert.That(Drop(1.4, 19).Kept, Is.EqualTo(last).Within(1e-9));
            Assert.That(Drop(1.4, 22).Kept, Is.EqualTo(last).Within(0.005), "no step where clean ends");
            foreach (double turn in new[] { 35, 45, 58 })
            {
                double kept = Drop(1.4, turn).Kept;
                Assert.That(kept, Is.LessThan(last - 0.02), $"{turn} deg");
                last = kept;
            }
        }

        [Test]
        public void ASketchySpinIsStillTheSpinAndSlidesRound()
        {
            var d = Drop(2, 320);
            Assert.That(d.Trick, Is.EqualTo("Backside 360"));
            Assert.That(angle(d.R.Heading), Is.EqualTo(-40).Within(0.5));
            d = Drop(1.4, 124);
            Assert.That((d.L.Quality, d.Trick), Is.EqualTo((LandingQuality.Sketchy, (string)null)), "too far across to have made it");
        }

        [Test]
        public void HardlySpunOrAHopIsNoCatch()
        {
            Assert.That(Drop(2, 70, spun: false).L.Quality, Is.EqualTo(LandingQuality.Clean), "across a lip, not turned");
            var hop = Drop(0.05, 80, climb: 2.7);
            TestContext.WriteLine($"hop: {f(hop.L.Air)} s, {f(hop.L.Impact, 1)} m/s");
            Assert.That(hop.L.Quality, Is.EqualTo(LandingQuality.Sketchy));
            Assert.That(hop.Fell, Is.Null);
        }

        [TestCase(30, LandingQuality.Clean)]
        [TestCase(-50, LandingQuality.Sketchy)]
        [TestCase(180, LandingQuality.Crash)]
        public void TheFlipIsJudgedAsItWas(double flip, LandingQuality want) => Assert.That(Drop(2, flip: flip).L.Quality, Is.EqualTo(want));

        // ---- what keeps the old rules

        [Test]
        public void ABumpFieldAsksForNoSoak()
        {
            Down On(IGround g)
            {
                var r = new Rider(g, null) { PressMode = PressMode.Off };
                r.Reset(3, -30, Math.PI);
                r.LeaveSnow(Tuning.LateNever);
                r.Z = g.groundHeight(3, -30) + 8; r.Vy = -4;
                return Fall(r);
            }
            Down bumps = On(new MogulPlane(25, 0.7, MogulShape.Default)), plain = On(new PlaneGround(-25));
            TestContext.WriteLine($"into the bumps {f(bumps.L.Impact, 1)} m/s, smooth {f(plain.L.Impact, 1)}");
            Assert.That(LandTune.Drop(bumps.L.Impact), Is.GreaterThan(LandTune.Real.Stiff), "hard enough to be a fall on smooth snow");
            Assert.That(plain.L.Quality, Is.EqualTo(LandingQuality.Crash));
            Assert.That(bumps.L.Quality, Is.Not.EqualTo(LandingQuality.Crash));
        }

        [Test]
        public void ArcadeIsAsItWas([Values] bool squat)
        {
            Down At(double up, double turn = 0) => Drop(up, turn, (r, i) => i.Squat = squat, mode: JumpMode.Arcade);
            var d = At(5);
            Assert.That(d.L.Quality, Is.EqualTo(LandingQuality.Clean));
            Assert.That(d.Kept, Is.EqualTo(1 - 0.08 - 0.012 * d.L.Impact).Within(1e-9));
            Assert.That(d.R.LandingShock, Is.EqualTo(d.L.Impact / 12).Within(1e-9));
            Assert.That(At(2, 45).L.Quality, Is.EqualTo(LandingQuality.Clean), "to 53 degrees");
            var across = At(2, 70);
            Assert.That(across.L.Quality, Is.EqualTo(LandingQuality.Sketchy));
            Assert.That(across.Kept, Is.EqualTo(1 - 0.5 - 0.03 * across.L.Impact).Within(1e-9));
            Assert.That(At(5, 70).Fell, Is.EqualTo(FallReason.Crash));
        }

        /// <summary>a plain landing with nothing to judge rides on exactly as with the first rules</summary>
        [Test]
        public void AnEasyLandingIsTheOldOne()
        {
            Down now = Drop(1.5, 10), old = Drop(1.5, 10, tune: LandTune.Off);
            Assert.That((now.R.Vx, now.R.Vy, now.R.Heading, now.R.LandingShock),
                Is.EqualTo((old.R.Vx, old.R.Vy, old.R.Heading, old.R.LandingShock)));
        }

        [Test]
        public void NoNumberIsNoFall()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateNever);
            r.Vx = double.NaN;
            LandingQuality? how = null;
            r.Landed += l => how = l.Quality;
            Tricks.Land(r, 0, new Input());
            Assert.That(how, Is.EqualTo(LandingQuality.Clean));
            Assert.That(r.Crashed, Is.Zero);
        }

        [Test]
        public void TheKnobsParseOverRealistic()
        {
            Assert.AreSame(LandTune.Real, LandTune.Parse(null, JumpMode.Real));
            Assert.AreSame(LandTune.Off, LandTune.Parse("", JumpMode.Arcade));
            Assert.AreSame(LandTune.Off, LandTune.Parse("stiff=9", JumpMode.Arcade), "Arcade is always off");
            Assert.AreSame(LandTune.Off, LandTune.Parse(" OFF ", JumpMode.Real));
            Assert.AreEqual("clean=30,catch=60,stiff=8,soak=13,window=0.3", LandTune.Parse("stiff=8, clean=30", JumpMode.Real).ToString());
            var odd = LandTune.Parse("clean=90,catch=0,stiff=0,soak=0,window=0", JumpMode.Real);
            Assert.That(odd.Catch > odd.Clean && odd.Soak >= odd.Stiff && odd.Stiff > 0 && odd.Window > 0, "nothing divides by none");
            foreach (string bad in new[] { "legs=1", "stiff=-1", "soak=NaN", "clean" })
                Assert.Throws<FormatException>(() => LandTune.Parse(bad, JumpMode.Real), bad);
            Assert.That(Drop(3, tune: LandTune.Parse("stiff=8", JumpMode.Real)).L.Quality, Is.EqualTo(LandingQuality.Clean), "he rides them");
        }

        // ---- off a kicker

        [TestCase(false, 3.7, LandingQuality.Clean)]
        [TestCase(false, 4.3, LandingQuality.Sketchy)]
        [TestCase(false, 7.7, LandingQuality.Sketchy)]
        [TestCase(false, 8.3, LandingQuality.Crash)]
        [TestCase(true, 8.2, LandingQuality.Clean)]
        [TestCase(true, 8.8, LandingQuality.Sketchy)]
        [TestCase(true, 12.7, LandingQuality.Sketchy)]
        [TestCase(true, 13.3, LandingQuality.Crash)]
        public void AKickersLandingGoesByHowHeLeftIt(bool popped, double up, LandingQuality want)
        {
            foreach (bool squat in new[] { false, true })
                foreach (var tune in new[] { LandTune.Real, LandTune.Off })
                {
                    var d = Drop(up, hands: (r, i) => { r.OffKicker = !popped; r.PoppedKicker = popped; i.Squat = squat; }, tune: tune);
                    Assert.That(d.L.Quality, Is.EqualTo(want), $"squat {squat}, rules {tune}");
                    Assert.That((d.R.OffKicker, d.R.PoppedKicker), Is.EqualTo((false, false)), "the next landing is his legs' again");
                }
        }

        /// <summary>a pop at a speed its sign calls good is never a fall his own legs would have ridden away</summary>
        [Test]
        public void APopIsNoFallBeforeSoftLegsGiveWay() =>
            Assert.That(AirTune.Real.PopDrop, Is.GreaterThanOrEqualTo(LandTune.Real.Soak));

        [Test]
        public void APopsSketchyLimitTurnsOffAlone()
        {
            var off = AirTune.Parse("pophard=0", JumpMode.Real);
            Assert.That(off.OffKicker(12, true), Is.EqualTo(LandingQuality.Clean));
            Assert.That(off.OffKicker(14, true), Is.EqualTo(LandingQuality.Crash));
        }

        [Test]
        public void APopsLimitTurnedOffLeavesItToHisLegs()
        {
            var off = AirTune.Parse("popdrop=0", JumpMode.Real);
            bool told = false;
            var d = Drop(3, hands: (r, i) => { r.AirKnobs = off; r.PoppedKicker = true; told |= LandingAim.GetLow(r); });
            Assert.That((d.L.Quality, told), Is.EqualTo((LandingQuality.Crash, true)), "and he is told to get low");
        }

        // ---- the warning

        /// <summary>how long before the snow he is first told to get low (s), straight-legged; NaN: never</summary>
        static double Told(double up, JumpMode mode = JumpMode.Real)
        {
            double first = double.NaN, air = 0;
            Drop(up, hands: (r, i) =>
            {
                air = r.AirTime;
                if (double.IsNaN(first) && LandingAim.GetLow(r)) first = air;
            }, mode: mode);
            return air - first;
        }

        [Test]
        public void HeIsToldToGetLowInTimeToDoIt()
        {
            Assert.That(Told(3), Is.GreaterThan(0.7), "from the edge on");
            Assert.That(Told(8), Is.EqualTo(0.9).Within(0.03));
            Assert.That(Told(1.5), Is.NaN, "his legs take it");
            Assert.That(Told(8, JumpMode.Arcade), Is.NaN);
        }

        [Test]
        public void OnceHisLegsAreBentHeIsNotTold()
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Reset(0, 0, 0); r.LeaveSnow(Tuning.LateNever); r.Z = 3;
            r.Update(DT, new Input { Squat = true });
            Assert.That(LandingAim.GetLow(r), Is.False);
            r.Update(DT, new Input());
            Assert.That(LandingAim.GetLow(r), Is.True, "let go again");
            r.OffKicker = true;
            Assert.That(LandingAim.GetLow(r), Is.False, "off a kicker a squat changes nothing");
            r.OffKicker = false; r.PoppedKicker = true;
            Assert.That(LandingAim.GetLow(r), Is.False, "nor popped off one");
        }

        /// <summary>over the last of a slope and down onto the flat: under him now is soft, where he comes down is not</summary>
        [Test]
        public void TheWarningReadsTheSnowHeWillMeet()
        {
            double t = Math.Tan(35 * D);
            var g = FnGround.FromGrad((x, y) => -t * Math.Min(y, 3), (x, y) => (0, y < 3 ? -t : 0));
            var r = new Rider(g, null) { PressMode = PressMode.Off };
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateNever);
            r.Z = 2.5; r.Vy = 5; r.Vz = -5 * t;
            Assert.That(LandingAim.GetLow(r), Is.True);
            Assert.That(Fall(r).L.Quality, Is.EqualTo(LandingQuality.Crash));
        }
    }
}
