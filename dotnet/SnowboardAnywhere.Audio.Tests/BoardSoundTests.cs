using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Audio.Tests;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The recorded board through the shipped RideAudio, on stand-in noise in every slot: each snow in its own band and level,
    /// what a carve, a brake, a push and a landing do, and what stops them.
    /// </summary>
    public class BoardSoundTests
    {
        const int SR = 48000, Frame = 800;
        const double Dt = 1 / 60.0;

        static RideAudio Audio(params (string, WindClip[])[] slots) =>
            new RideAudio(SR, new Rng(1).next, SoundTakesTests.Takes(slots), 5) { log = new List<Voice>() };

        static RockScrapeTests.Riding On(BoardSlot snow, double speed = 14)
        {
            var r = new RockScrapeTests.Riding { speed = speed, onGround = true, toeSign = 1 };
            r.snow.groomed = snow == BoardSlot.Groomed ? 1 : 0;
            r.snow.powder = snow == BoardSlot.Powder ? 1 : 0;
            r.snow.ice = snow == BoardSlot.Ice ? 1 : 0;
            return r;
        }

        static float[] Ride(RideAudio audio, IRideSounds r, double seconds)
        {
            int frames = (int)Math.Round(seconds * 60);
            var left = new float[frames * Frame];
            var right = new float[left.Length];
            for (int f = 0; f < frames; f++)
            {
                audio.Update(r, Dt);
                audio.synth.Render(left, right, f * Frame, Frame);
            }
            return left;
        }

        static float Level(RideAudio audio, BoardSlot slot) => audio.synth.board.Params[BoardVoice.Gain + (int)slot];
        static float Loudest(RideAudio audio) => audio.synth.board.Params.Take(SoundTakes.Steady).Max();
        static double Rms(IEnumerable<float> x) => Math.Sqrt(x.Average(v => (double)v * v));

        /// <summary>the share of the power over <paramref name="hz"/></summary>
        static double Above(float[] x, float hz)
        {
            var high = new Biquad(FilterType.highpass);
            high.Set(hz, -3, SR);
            return Math.Pow(Rms(x.Select(high.Process)) / Rms(x), 2);
        }

        [Test]
        public void YourOwnChairKnocksOverATowerWithTheRecordingsAndNeverBeeps()
        {
            var clips = Enumerable.Range(1, 3).Select(i => SoundTakesTests.Noise(0.2 * i, seed: (uint)i)).ToArray();
            var audio = Audio((WorldTakes.FolderOf(WorldSlot.LiftClunk), clips));
            var chair = new RockScrapeTests.Riding { onLift = true, speed = 5 };
            Ride(audio, chair, 1); // boarded, its chime over
            audio.log.Clear();
            var knocks = new List<Voice>();
            for (int tower = 0; tower < 12; tower++)
            {
                chair.chairPassed = true;
                Ride(audio, chair, Dt);
                chair.chairPassed = false;
                Ride(audio, chair, 1);
                Assert.That(audio.log, Has.Count.EqualTo(1), "one knock a tower, and no tone");
                Assert.That(audio.log[0].take, Is.Not.Null, "a recording");
                knocks.Add(audio.log[0]);
                audio.log.Clear();
            }
            for (int i = 1; i < knocks.Count; i++)
                Assert.That(knocks[i].take, Is.Not.SameAs(knocks[i - 1].take), "never the same one twice running");
            Assert.That(knocks.Select(k => k.rate).Distinct().Count(), Is.EqualTo(12), "nor at the same pitch");
        }

        /// <summary>a press or a rail about to go is heard in the board's own scrape, rising all the way, never as a tone</summary>
        [Test]
        public void LosingABalanceScrapesHarderAndNeverBeeps(
            [Values(BoardSlot.Groomed, BoardSlot.Powder, BoardSlot.Ice)] BoardSlot snow, [Values] bool rail)
        {
            var audio = Audio();
            var r = On(snow, 8);
            if (rail) r.grind = JibType.Rail;
            var slot = snow == BoardSlot.Powder ? BoardSlot.PowderPush : BoardSlot.Brake;
            float Heard() => rail ? audio.synth.p[Synth.SGAIN + Synth.SKID] : Level(audio, slot);
            Ride(audio, r, 1);
            audio.log.Clear();
            float was = Heard();
            foreach (double tip in new[] { 0.3, 0.6, 1 })
            {
                r.tipping = tip;
                Ride(audio, r, 1);
                Assert.That(Heard(), Is.GreaterThan(was + 0.02f), $"at {tip}");
                was = Heard();
            }
            Assert.That(audio.log, Is.Empty, "no creak");
            r.tipping = 0;
            Ride(audio, r, 1);
            Assert.That(Heard(), Is.LessThan(0.01f), "he has it back");
        }

        [Test]
        public void GettingOnAndOffALiftPlaysRecordingsAndNeverBeeps()
        {
            var clunks = Enumerable.Range(1, 3).Select(i => SoundTakesTests.Noise(0.2 * i, seed: (uint)i)).ToArray();
            var audio = Audio((WorldTakes.FolderOf(WorldSlot.LiftClunk), clunks),
                (SoundTakes.FolderOf(BoardSlot.LandGroomed), new[] { SoundTakesTests.Noise(0.3, seed: 9) }));
            var r = new RockScrapeTests.Riding { onGround = true };
            Ride(audio, r, 1);
            Take last = null;
            for (int lap = 0; lap < 8; lap++)
            {
                audio.log.Clear();
                r.onLift = true;
                Ride(audio, r, 1);
                Assert.That(audio.log, Has.Count.EqualTo(1), "the seat, and no tone");
                var seat = audio.log[0];
                Assert.That(seat.take, Is.Not.Null.And.Not.SameAs(last), "a recording, not the last one again");

                audio.log.Clear();
                r.onLift = false;
                Ride(audio, r, 1);
                Assert.That(audio.log, Has.Count.EqualTo(2), "the board on the snow, then the empty chair");
                Assert.That(audio.log.Select(v => v.take), Has.None.Null);
                Assert.That(audio.log[1].take, Is.Not.SameAs(seat.take));
                Assert.That(audio.log[0].take, Is.Not.SameAs(audio.log[1].take), "getting off is not getting on");
                last = audio.log[1].take;
            }
        }

        [TestCase(BoardSlot.Powder, BoardSlot.LandPowder)]
        [TestCase(BoardSlot.Groomed, BoardSlot.LandGroomed)]
        [TestCase(BoardSlot.Ice, BoardSlot.LandIce)]
        public void SteppingOffALiftSoundsLikeTheSnowAtTheTop(BoardSlot top, BoardSlot landing)
        {
            var landings = new[] { BoardSlot.LandPowder, BoardSlot.LandGroomed, BoardSlot.LandIce };
            var audio = Audio(landings.Select(s => (SoundTakes.FolderOf(s), new[] { SoundTakesTests.Noise(0.1 * (int)s) })).ToArray());
            var chair = On(BoardSlot.Groomed);
            chair.onLift = true;
            Ride(audio, chair, 1);
            audio.log.Clear();
            Ride(audio, On(top, 0.2), 0.2);
            Assert.That(audio.log.Single().take.Seconds, Is.EqualTo(0.1 * (int)landing).Within(0.02));
        }

        [Test]
        public void YourOwnChairHasALowRollThatSlowlySwellsAndStopsWhenYouStepOff()
        {
            var motor = Enumerable.Range(1, 2).Select(i => SoundTakesTests.Noise(6, seed: (uint)i)).ToArray();
            var chair = new RockScrapeTests.Riding { onLift = true, speed = 5 };
            float[] Seated(RideAudio audio)
            {
                Ride(audio, chair, 3); // the boarding chime and the bull wheel over
                return Ride(audio, chair, 20);
            }
            var rolling = Audio((WorldTakes.FolderOf(WorldSlot.LiftMotor), motor));
            float[] with = Seated(rolling), without = Seated(Audio());
            Assert.That(Rms(with), Is.GreaterThan(1.3 * Rms(without)), "heard over the wind and the hum");
            // the level's swing at each rate, over a tenth of a second at a time
            double[] level = Enumerable.Range(0, 200).Select(i => Rms(with.Skip(i * SR / 10).Take(SR / 10))).ToArray();
            double Swing(double hz) => new System.Numerics.Complex(
                level.Select((v, i) => v * Math.Cos(2 * Math.PI * hz * i / 10)).Average(),
                level.Select((v, i) => v * Math.Sin(2 * Math.PI * hz * i / 10)).Average()).Magnitude;
            foreach (double other in new[] { 0.3, 0.5, 1.2, 2, 3.1 })
                Assert.That(Swing(LiftRumble.Swells), Is.GreaterThan(3 * Swing(other)), $"it swells slowly, not at {other} Hz");

            var stopped = new RockScrapeTests.Riding { onGround = true };
            Ride(rolling, stopped, 3);
            var bare = Audio();
            Seated(bare);
            Ride(bare, stopped, 3);
            Assert.That(Rms(Ride(rolling, stopped, 2)), Is.EqualTo(Rms(Ride(bare, stopped, 2))).Within(1e-4), "none of it once off");
        }

        [Test]
        public void EachSnowKeepsToItsOwnBandAndPowderIsNearlySilent()
        {
            float[] Glide(BoardSlot snow)
            {
                var audio = Audio();
                Ride(audio, On(snow), 0.5);
                return Ride(audio, On(snow), 2);
            }
            float[] powder = Glide(BoardSlot.Powder), groomed = Glide(BoardSlot.Groomed), ice = Glide(BoardSlot.Ice);
            Assert.That(Rms(powder), Is.LessThan(0.6 * Rms(groomed)));
            Assert.That(Above(powder, 1500), Is.LessThan(0.02), "powder is low");
            Assert.That(Above(groomed, 2500), Is.LessThan(0.35), "a groomer is in the middle, with some top so it is not hollow");
            Assert.That(Above(ice, 2500), Is.GreaterThan(0.4), "ice is high");
        }

        [Test]
        public void ACarveIsASliceAndThenAQuieterHold()
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            Ride(audio, r, 0.5);
            float flat = Level(audio, BoardSlot.Carve), glide = Level(audio, BoardSlot.Groomed);
            r.edgeAngle = 0.8;
            Ride(audio, r, 0.15);
            float slice = Level(audio, BoardSlot.Carve);
            Ride(audio, r, 1.5);
            float hold = Level(audio, BoardSlot.Carve);
            Assert.That(flat, Is.LessThan(1e-3f));
            Assert.That(slice, Is.GreaterThan(1.3f * hold));
            Assert.That(hold, Is.GreaterThan(0.05f));
            Assert.That(Level(audio, BoardSlot.Groomed), Is.LessThan(0.5f * glide), "the glide makes room");
        }

        /// <summary>Rider.TurnRound flips the edge and its toe side together: the same edge in the snow</summary>
        [Test]
        public void TurningRoundOnTheSameEdgeIsNoNewSlice([Values] bool turnsRound)
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            r.edgeAngle = 0.8;
            Ride(audio, r, 2);
            float hold = Level(audio, BoardSlot.Carve);
            r.edgeAngle = -0.8;
            if (turnsRound) r.toeSign = -1;
            Ride(audio, r, 0.15);
            Assert.That(Level(audio, BoardSlot.Carve), turnsRound ? Is.EqualTo(hold).Within(0.01f) : Is.GreaterThan(1.3f * hold));
        }

        [Test]
        public void ToeSideIsBrighterThanHeelAndAHardCarveBrighterStill()
        {
            float Corner(double edge, double hard = 0)
            {
                var audio = Audio();
                var r = On(BoardSlot.Groomed);
                r.edgeAngle = edge;
                r.hardCarve = hard;
                r.lateralG = 2.5 * hard;
                Ride(audio, r, 0.5);
                return audio.synth.board.Params[BoardVoice.High + (int)BoardSlot.Carve];
            }
            Assert.That(Corner(0.8), Is.GreaterThan(1.1f * Corner(-0.8)));
            Assert.That(Corner(0.8, 1), Is.GreaterThan(1.1f * Corner(0.8)));
        }

        [Test]
        public void IceScrapesInTheCarvesPlace()
        {
            var audio = Audio();
            var r = On(BoardSlot.Ice);
            r.edgeAngle = 0.8;
            Ride(audio, r, 1);
            Assert.That(Level(audio, BoardSlot.Carve), Is.LessThan(0.2f * Level(audio, BoardSlot.Ice)));
        }

        /// <summary>on stand-in noise, so whatever gaps or beat there are, the synth put there</summary>
        [TestCase(1, 0, 0), TestCase(1, 0.8, 0), TestCase(1, 0, 0.6), TestCase(0, 0, 0)]
        public void IceIsOneScrapeAndNeverTicks(double ice, double edge, double scrape)
        {
            var audio = Audio();
            var r = On(BoardSlot.Ice);
            r.snow.ice = ice;
            r.snow.chop = 1 - ice; // broken snow has ice in it
            r.edgeAngle = edge;
            r.scrape = scrape;
            Ride(audio, r, 4); // past the slice or the rush at its start
            new Roughness(Ride(audio, r, 4), SR).AssertOneScrape($"ice {ice}, edge {edge}, scrape {scrape}");
        }

        [Test]
        public void IceRisesAndBrightensWithSpeedAndTheEdge()
        {
            (float level, float corner) Ice(double speed, double edge)
            {
                var audio = Audio();
                var r = On(BoardSlot.Ice, speed);
                r.edgeAngle = edge;
                Ride(audio, r, 1);
                return (Level(audio, BoardSlot.Ice), audio.synth.board.Params[BoardVoice.High + (int)BoardSlot.Ice]);
            }
            var slow = Ice(6, 0);
            var fast = Ice(20, 0);
            var edged = Ice(20, 0.8);
            Assert.That(fast.level, Is.GreaterThan(1.3f * slow.level));
            Assert.That(edged.level, Is.GreaterThan(1.3f * fast.level));
            Assert.That(fast.corner, Is.GreaterThan(slow.corner + 1000));
            Assert.That(edged.corner, Is.GreaterThan(fast.corner + 1000));
        }

        [Test]
        public void ABrakeRushesAndDiesOffWhileItIsHeld()
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            Ride(audio, r, 0.5);
            r.scrape = 1;
            Ride(audio, r, 0.15);
            float rush = Level(audio, BoardSlot.Brake);
            Ride(audio, r, 3);
            Assert.That(rush, Is.GreaterThan(0.5f));
            Assert.That(Level(audio, BoardSlot.Brake), Is.LessThan(0.25f * rush).And.GreaterThan(0.02f));
        }

        [Test]
        public void PowderGivesOneSoftPushForACarveOrABrake([Values] bool brakes)
        {
            var audio = Audio();
            var r = On(BoardSlot.Powder);
            Ride(audio, r, 0.5);
            if (brakes) r.scrape = 1; else { r.edgeAngle = 0.8; r.lateralG = 1.5; }
            Ride(audio, r, 0.15);
            float push = Level(audio, BoardSlot.PowderPush);
            Assert.That(push, Is.GreaterThan(0.1f));
            Assert.That(Level(audio, BoardSlot.Carve) + Level(audio, BoardSlot.Brake), Is.LessThan(push));
            Ride(audio, r, 3);
            Assert.That(Level(audio, BoardSlot.PowderPush), Is.LessThan(0.1f * push));
        }

        /// <summary>chop and slush have no slot of their own; no snow goes silent, nor to more than one whole snow</summary>
        [TestCase(1, 0, 0, 20), TestCase(0, 1, 0, 20), TestCase(0, 0, 1, 20), TestCase(0, 0, 0, 20), TestCase(0, 0, 0, 45)]
        public void EverySnowIsAMixOfTheThree(double chop, double slush, double ice, double slope)
        {
            var s = SnowShares.Of(new SnowState { groomed = 0, chop = chop, slush = slush, ice = ice }, slope, 0);
            Assert.That(s.Powder + s.Groomed + s.Ice, Is.EqualTo(1).Within(1e-9));
            if (chop > 0) Assert.That((s.Powder > 0.3, s.Ice > 0.2), Is.EqualTo((true, true)), "part soft, part scrape");
            if (slush > 0) Assert.That(s.Powder, Is.GreaterThan(0.7));
            if (slope > 40) Assert.That(s.Ice, Is.GreaterThan(0.5), "steep crust scrapes");
        }

        [Test]
        public void TheWindRisesWithSpeedAndATuckAndDropsOnAChair()
        {
            float Wind(double speed, bool tuck = false, bool lift = false)
            {
                var audio = Audio();
                var r = On(BoardSlot.Groomed, speed);
                r.tuck = tuck;
                r.onLift = lift;
                Ride(audio, r, 1);
                return Level(audio, BoardSlot.Wind);
            }
            Assert.That(Wind(20), Is.GreaterThan(2 * Wind(10)));
            Assert.That(Wind(20, tuck: true), Is.GreaterThan(1.3f * Wind(20)));
            Assert.That(Wind(20, lift: true), Is.LessThan(0.3f * Wind(20)));
            Assert.That(Wind(3), Is.EqualTo(0));
        }

        [Test]
        public void TheBoardStopsAtTheLipAndOnlyTheAirIsLeft()
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            r.edgeAngle = 0.8;
            r.scrape = 0.6;
            Ride(audio, r, 1);
            r.onGround = false;
            Ride(audio, r, 0.1);
            for (var slot = BoardSlot.Powder; slot < BoardSlot.Wind; slot++) Assert.That(Level(audio, slot), Is.LessThan(1e-3f), $"{slot}");
            Assert.That(Level(audio, BoardSlot.Wind), Is.GreaterThan(0.02f));
        }

        [Test]
        public void NoSnowSoundOnARailALiftOrFoot([Values("rail", "lift", "foot")] string where)
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            Ride(audio, r, 0.5);
            if (where == "rail") r.grind = JibType.Rail;
            r.onLift = where == "lift";
            r.onFoot = r.Unstrapped = where == "foot";
            Ride(audio, r, 0.5);
            for (var slot = BoardSlot.Powder; slot < BoardSlot.Wind; slot++) Assert.That(Level(audio, slot), Is.LessThan(1e-3f), $"{slot}");
        }

        static Voice[] Land(RideAudio audio, RockScrapeTests.Riding r, double shock, double air = 1)
        {
            TouchDown(audio, r, shock, air);
            Ride(audio, r, Dt);
            return audio.log.ToArray();
        }

        /// <summary>up to the frame that lands, which the next Ride plays</summary>
        static void TouchDown(RideAudio audio, RockScrapeTests.Riding r, double shock, double air)
        {
            r.landingShock = 0;
            Ride(audio, r, 0.5);
            r.onGround = false;
            Ride(audio, r, air);
            audio.log.Clear();
            r.onGround = true;
            r.landingShock = shock;
        }

        static float[] Heard(BoardSlot snow, double shock)
        {
            var audio = Audio();
            var r = On(snow, 0.2); // too slow to glide: the hit alone
            TouchDown(audio, r, shock, 1);
            return Ride(audio, r, 0.4);
        }

        [Test]
        public void ALandingSoundsLikeItsSnowAndItsSize()
        {
            float[] powder = Heard(BoardSlot.Powder, 0.8), groomed = Heard(BoardSlot.Groomed, 0.8), ice = Heard(BoardSlot.Ice, 0.8);
            Assert.That(Above(ice, 2000), Is.GreaterThan(4 * Above(groomed, 2000)), "ice cracks");
            Assert.That(Above(groomed, 500), Is.GreaterThan(2 * Above(powder, 500)), "a groomer crunches, powder only gives");
            foreach (var snow in new[] { BoardSlot.Powder, BoardSlot.Groomed, BoardSlot.Ice })
            {
                double small = Rms(Heard(snow, 0.1)), medium = Rms(Heard(snow, 0.45)), big = Rms(Heard(snow, 0.9));
                Assert.That(medium, Is.GreaterThan(1.25 * small), $"{snow}");
                Assert.That(big, Is.GreaterThan(1.25 * medium), $"{snow}");
            }
        }

        [Test]
        public void ALandingOnBareRockIsHard()
        {
            var audio = Audio();
            var r = On(BoardSlot.Powder);
            r.surface.Rock = 1;
            Assert.That(Land(audio, r, 0.5).Any(v => v.filter == FilterType.highpass), Is.True);
        }

        [Test]
        public void TwoLandingsAlikeNeverSoundTheSame()
        {
            var folder = SoundTakes.FolderOf(BoardSlot.LandGroomed);
            var audio = Audio((folder, new[] { SoundTakesTests.Noise(0.3), SoundTakesTests.Noise(0.3, seed: 4) }));
            var r = On(BoardSlot.Groomed);
            Voice[] last = Land(audio, r, 0.5);
            for (int i = 0; i < 10; i++)
            {
                var now = Land(audio, r, 0.5);
                Assert.That(now.Length, Is.EqualTo(last.Length));
                Assert.That(now.Single(v => v.take != null).take, Is.Not.SameAs(last.Single(v => v.take != null).take));
                Assert.That(now.Select(v => (v.freq, v.gain)), Is.Not.EqualTo(last.Select(v => (v.freq, v.gain))));
                last = now;
            }
        }

        [Test]
        public void SkimmingAcrossABumpIsNoLanding()
        {
            var audio = Audio();
            Assert.That(Land(audio, On(BoardSlot.Groomed), 0.02, air: 0.05), Is.Empty);
            Assert.That(Land(audio, On(BoardSlot.Groomed), 0.02, air: 1), Is.Not.Empty, "a soft one after real air is heard");
        }

        [Test]
        public void ARestSilencesTheBoardAndAPlacementIsNoLanding()
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            r.edgeAngle = 0.8;
            r.scrape = 0.8;
            Ride(audio, r, 1);
            float before = Loudest(audio);
            audio.Rest(Dt);
            Assert.That(Loudest(audio), Is.InRange(0.5f * before, 0.95f * before), "eased, not cut");
            for (int i = 0; i < 90; i++) audio.Rest(Dt);
            Assert.That(Loudest(audio), Is.LessThan(1e-3f));

            r.onGround = false;
            Ride(audio, r, 1);
            audio.log.Clear();
            r.onGround = true;
            r.landingShock = 0.9;
            audio.Placed(r);
            Ride(audio, r, 0.5);
            Assert.That(audio.log, Is.Empty);
        }

        /// <summary>the rock was approved by ear: its params are the same with the recorded snow as without</summary>
        [Test]
        public void TheRockSoundsAreUntouched()
        {
            var recorded = Audio();
            var synthesized = new RideAudio(SR, new Rng(1).next) { log = new List<Voice>() };
            var r = On(BoardSlot.Groomed);
            for (int f = 0; f < 240; f++)
            {
                r.surface.Rock = f < 120 ? 1 : 0.4;
                r.surface.Scree = f < 120 ? 0 : 0.5;
                r.edgeAngle = 0.8 * Math.Sin(f * 0.05);
                r.skid = f % 90 < 30 ? 0.7 : 0;
                recorded.Update(r, Dt);
                synthesized.Update(r, Dt);
                float[] Rock(RideAudio a) => a.synth.p.Skip(Synth.SGAIN).Take(2 * Synth.SCRAPES)
                    .Append(a.synth.p[Synth.GAIN + (int)Synth.L.rockBody]).Concat(a.synth.stone.Params).ToArray();
                Assert.That(Rock(recorded), Is.EqualTo(Rock(synthesized)), $"frame {f}");
            }
            (int, double, double)[] Ticks(RideAudio a) => a.log.Select(v => (v.frame, v.freq, v.gain)).ToArray();
            Assert.That(Ticks(recorded), Is.EqualTo(Ticks(synthesized)), "the ticks");
        }

        [Test]
        public void TheOldSnowComesBackAndTheRecordedOneGoes()
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            Ride(audio, r, 1);
            float old = audio.synth.p[Synth.GAIN + (int)Synth.L.flowGroom];
            audio.Recorded = false;
            Ride(audio, r, 1);
            Assert.That(old, Is.LessThan(1e-3f));
            Assert.That(audio.synth.p[Synth.GAIN + (int)Synth.L.flowGroom], Is.GreaterThan(0.05f));
            Assert.That(Loudest(audio), Is.LessThan(1e-3f));
        }

        [Test]
        public void NoSteadySoundRepeats([Values(BoardSlot.Powder, BoardSlot.Groomed, BoardSlot.Ice)] BoardSlot snow)
        {
            var audio = Audio((SoundTakes.FolderOf(snow), new[] { SoundTakesTests.Noise(2) })); // a 2 s recording, as the old loop was
            Ride(audio, On(snow), 0.5);
            var x = Ride(audio, On(snow), 5);
            double Match(int apart)
            {
                double ab = 0, aa = 0, bb = 0;
                for (int i = 0; i < SR; i++) { double a = x[i], b = x[i + apart]; ab += a * b; aa += a * a; bb += b * b; }
                return Math.Abs(ab) / Math.Sqrt(aa * bb);
            }
            Assert.That(Match((int)(1.85 * SR)), Is.LessThan(0.4), "a lap of the recording less its seam");
            Assert.That(Match(2 * SR), Is.LessThan(0.4));
        }

        [Test]
        public void ABadFrameOrParamIsDroppedAndTheRideComesBack([Values(double.NaN, double.PositiveInfinity)] double bad)
        {
            var audio = Audio();
            var r = On(BoardSlot.Groomed);
            Ride(audio, r, 0.5);
            r.speed = r.edgeAngle = r.lateralG = r.scrape = r.hardCarve = bad;
            r.snow.powder = r.snow.ice = bad;
            Assert.That(Ride(audio, r, 0.1), Has.All.Matches<float>(float.IsFinite));
            r = On(BoardSlot.Groomed);
            r.scrape = 0.5;
            Ride(audio, r, 0.2);
            for (int i = 0; i < BoardVoice.Count; i++)
            {
                audio.synth.board.Params[i] = (float)bad;
                Assert.That(Ride(audio, r, Dt), Has.All.Matches<float>(float.IsFinite), $"param {i}");
            }
            var after = Ride(audio, r, 1);
            Assert.That(after, Has.All.Matches<float>(float.IsFinite));
            Assert.That(Rms(after), Is.GreaterThan(0.005));
        }
    }
}
