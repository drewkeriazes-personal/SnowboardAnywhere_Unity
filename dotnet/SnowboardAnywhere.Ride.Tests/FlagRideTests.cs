using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.TreeKit.Tests;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>
    /// The new feature flags change the ride, not just the save: each is set through its settings row and applied by
    /// RideSettings, as RideFlow does, and the slow start, the pull, the yeti and the trees' snow are what is checked.
    /// </summary>
    public class FlagRideTests
    {
        Settings _settings;
        GameOptions _options;
        List<string> _warned;

        [SetUp]
        public void SetUp()
        {
            _settings = Settings.Defaults();
            _options = Parsed();
            _warned = new List<string>();
        }

        static GameOptions Parsed(params string[] words) => GameOptions.Parse(words);
        void Set(string row, object v) => SettingsRows.ById(row).set(_settings, v);
        RideSettings Ride => RideSettings.From(_settings);
        void Apply(Rider r) => Ride.ApplyTo(r, _options, _warned.Add);

        // ---------------------------------------------------------------- L2 / R2 on snow

        [TestCase(null, SnowTriggers.Dig), TestCase("dig", SnowTriggers.Dig), TestCase("swing", SnowTriggers.Swing)]
        [TestCase("classic", SnowTriggers.Classic), TestCase("a later build's word", SnowTriggers.Dig)]
        public void TheTriggersFollowTheirRowAtOnce(string pick, SnowTriggers want)
        {
            var r = new Rider(Flat.Ground, null);
            if (pick != null) Set("snowTriggers", pick);
            Apply(r);
            Assert.AreEqual(want, r.SnowTriggers);
            Set("snowTriggers", "classic");
            Apply(r);
            Assert.AreEqual(SnowTriggers.Classic, r.SnowTriggers, "changed in the pause menu");
        }

        // ---------------------------------------------------------------- grind slow motion

        /// <summary>the seconds the ride and the trial run in a 0.1 s frame, 0.25 s into a rail</summary>
        (double ride, double trial) FrameOnARail()
        {
            var host = new FakeHost();
            var modes = new RideModes(host);
            modes.Pick(Mode.trial);
            modes.Place();
            modes.Trial.state = TrialState.running;
            modes.Trial.course = host.Courses[0];
            var r = host.FakeRide.Rider;
            Apply(r);
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
            r.Rail.Time = 0.25;
            double before = modes.Trial.time;
            modes.Step(0.1, new Input(), false);
            return (host.Ridden, modes.Trial.time - before);
        }

        [TestCase("off", 0.1), TestCase("light", 0.08), TestCase("strong", 0.05), TestCase("a later build's word", 0.1)]
        public void GrindSlowMotionSlowsTheRideOnARail(string pick, double ran)
        {
            Set("grindSlow", pick);
            var (ride, trial) = FrameOnARail();
            Assert.That(ride, Is.EqualTo(ran).Within(1e-9));
            Assert.That(trial, Is.EqualTo(ran).Within(1e-9), "the trial's clock slows with it");
        }

        [TestCase("jumpMode", "arcade"), TestCase("pressBalance", "off")]
        public void GrindSlowMotionLeavesArcadeAndPressBalanceOffAlone(string row, string v)
        {
            Set("grindSlow", "strong");
            Set(row, v);
            Assert.That(FrameOnARail().ride, Is.EqualTo(0.1).Within(1e-9));
            Assert.That(SettingsRows.ById("grindSlow").note(_settings), Is.Not.Null, "and the row says so");
        }

        [Test]
        public void TheCommandLineWinsOnTheKnobsItGivesOnly()
        {
            Set("grindSlow", "strong");
            _options = Parsed("-grind", "slow=0.2");
            Assert.That(FrameOnARail().ride, Is.EqualTo(0.08).Within(1e-9), "-grind gives slow");
            _options = Parsed("-grind", "cue=0");
            Assert.That(FrameOnARail().ride, Is.EqualTo(0.05).Within(1e-9), "-grind gives another knob: the flag stands");
            var r = new Rider(Flat.Ground, null);
            Apply(r);
            Assert.That(r.GrindTune.Cue, Is.Zero, "and the other knob holds");
            Assert.That(_warned, Is.Empty);
            _options = Parsed("-grind", "slow=fast");
            Assert.That(FrameOnARail().ride, Is.EqualTo(0.05).Within(1e-9), "one that does not parse falls back to the flag");
            Assert.That(_warned, Has.Count.EqualTo(1).And.Some.Contains("-grind ignored"));
        }

        // ---------------------------------------------------------------- line assist

        /// <summary>how far off the line x = 0 a rider starting 1 m off it is after 1.5 s straight down at 10 m/s</summary>
        double OffTheLine()
        {
            var p = Enumerable.Range(0, 51).SelectMany(i => new double[] { 0, -30 + 3 * i, 1, 1 }).ToArray();
            var lines = new TreeLines(new List<RunFeature>(), new BakedTreeLines { Step = 3, Lines = new[] { new BakedTreeLine { P = p } } });
            var r = new Rider(new PlaneGround(8), null) { Lines = lines };
            Apply(r);
            r.Surface.Groomed = 1;
            r.Reset(1, 0, 0);
            r.Vy = 10;
            for (int i = 0; i < 180; i++) r.Update(1.0 / 120, new Input());
            return Math.Abs(r.X);
        }

        [Test]
        public void LineAssistPullsARealisticRiderIn()
        {
            double off = OffTheLine();
            Set("lineAssist", true);
            double on = OffTheLine();
            Assert.That(on, Is.LessThan(0.5 * off), $"{on:F2} m off with it, {off:F2} m without");
            _options = Parsed("-lineAssist", "off");
            Assert.That(OffTheLine(), Is.EqualTo(off), "-lineAssist off wins");
            _options = Parsed("-lineAssist", "rate=0.8");
            Assert.That(OffTheLine(), Is.EqualTo(on), "a knob that is not the switch leaves the flag on");
            _options = Parsed("-lineAssist", "sideways");
            Assert.That(OffTheLine(), Is.EqualTo(on), "one that does not parse falls back to the flag");
        }

        [Test]
        public void LineAssistIsArcadesOwnInArcade()
        {
            Set("jumpMode", "arcade");
            string own = Ride.Assist(_options, _warned.Add).ToString();
            Set("lineAssist", true);
            Assert.That(Ride.Assist(_options, _warned.Add).ToString(), Is.EqualTo(own));
        }

        [Test]
        public void LineAssistKeepsTheTrialsBestsApartAndEndsARunningOne()
        {
            var host = new FakeHost();
            var modes = new RideModes(host);
            modes.Pick(Mode.trial);
            modes.Place();
            void ToTheTrial() => modes.Trial.setMode(Ride.JumpMode, Ride.Assist(_options, _warned.Add).Label);
            ToTheTrial();
            modes.Trial.state = TrialState.running;
            modes.Trial.course = host.Courses[0];
            ToTheTrial();
            Assert.That(host.Cancels, Is.Empty, "nothing changed");
            Set("lineAssist", true);
            Assert.That(Ride.Assist(_options, _warned.Add).Label, Is.EqualTo("on"), "the label its bests are kept under");
            ToTheTrial();
            Assert.That(host.Cancels, Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- the yeti

        static readonly Boundary Rope = new Boundary(new[] { new double[] { 0, 0, 1000, 0, 1000, 1000, 0, 1000 } }, "pack");

        static YetiEgg Egg(double? seed = null) => new YetiEgg(
            new Outrun(Flat.Ground, new Features(), "test", NoLifts.Instance, new MemorySaveStore()), new OutOfBounds(Rope, 0, seed));

        /// <summary>the times the yeti wakes in <paramref name="n"/> rope duckings, each past the last one's cooldown</summary>
        static int Wakes(YetiEgg egg, int n)
        {
            var r = new Rider(Flat.Ground, null);
            for (int i = 0; i < n; i++)
                foreach (double y in new[] { 990.0, 1010 })
                {
                    (r.X, r.Y) = (500, y);
                    egg.update(r, OutOfBounds.COOLDOWN + 1, false, false, false);
                }
            return egg.wakes;
        }

        [Test]
        public void TheYetiFlagSetsHowOftenTheRopeWakesIt()
        {
            int Of(string pick)
            {
                Set("yeti", pick);
                var egg = Egg(seed: 7);
                Ride.ApplyTo(egg, _options);
                return Wakes(egg, 600);
            }
            Assert.That(Of("rare"), Is.InRange(8, 35), "1 in 30 of 600");
            Assert.That(Of("often"), Is.InRange(90, 150), "1 in 5");
            Assert.That(Of("always"), Is.EqualTo(600));
            _options = Parsed("-yetiodds", "0");
            Assert.That(Of("always"), Is.Zero, "-yetiodds wins");
        }

        /// <summary>-yetiodds is live: the ride was made first, then the console changes it</summary>
        [Test]
        public void YetiOddsChangedMidGameWakesTheYeti()
        {
            var egg = Egg();
            void OnOption(string name) { if (RideSettings.Reads(name)) Ride.ApplyTo(egg, _options); }
            _options.Changed += OnOption;
            Assert.That(_options.Apply(new[] { "-yetiodds", "1" }, true), Is.Empty);
            Assert.That(Wakes(egg, 3), Is.EqualTo(3), "every ducking");
            _options.Reset("yetiodds");
            Assert.That(egg.dice.odds, Is.EqualTo(OutOfBounds.ODDS), "back to the setting's");
        }

        [Test]
        public void APackWithNoRopeHasNoDice() =>
            Assert.DoesNotThrow(() => Ride.ApplyTo(new YetiEgg(Egg().sim, null), _options));

        // ---------------------------------------------------------------- snow off the trees

        /// <summary>trees that let go in ten minutes stood in a loaded stand on a full gust</summary>
        int LetGo()
        {
            var trees = Enumerable.Range(0, 120).Select(i => new double[] { 0, i % 12 * 4 - 22, 8 + i / 12 * 2.5, 0, 15, 1.95 }).ToArray();
            var forest = new FlatForest(trees);
            var brush = new TreeBrush(forest, new NoPuffs(), new TreeSnowDay { Load = 1 }, FlatForest.Seeded(1));
            var unload = new TreeUnload(forest, brush);
            int n = 0;
            for (double t = 0; t < 600; t += 0.1)
            {
                brush.Update(new BrushRider { LastHit = "" }, 0.1);
                var f = new TreeUnload.Frame
                {
                    Clock = t, Stand = 0.8, Storm = 1, Gust = 0.1, Rate = FlagOptions.TreeSnowRate(_settings, _options),
                    CameraY = -4, CameraZ = 2, ViewNorth = 1,
                };
                if (unload.Step(f, out _)) n++;
            }
            return n;
        }

        sealed class NoPuffs : IPuffSink
        {
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) { }
            public void Commit() { }
        }

        [Test]
        public void TreeSnowDropsMoreOften()
        {
            int normal = LetGo();
            Set("treeSnow", "often");
            int often = LetGo();
            Set("treeSnow", "veryOften");
            int very = LetGo();
            TestContext.WriteLine($"in ten minutes: {normal}, {often}, {very}");
            Assert.That(normal, Is.GreaterThan(0));
            Assert.That(often, Is.InRange(1.8 * normal, 4.5 * normal));
            Assert.That(very, Is.GreaterThan(1.8 * often));
            _options = Parsed("-unload", "0");
            Assert.That(LetGo(), Is.Zero, "-unload wins");
        }
    }
}
