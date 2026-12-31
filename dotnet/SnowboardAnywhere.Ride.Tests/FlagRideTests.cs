using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;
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
            _settings = Settings.TsDefaults();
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

        // ---------------------------------------------------------------- skating on his own

        [Test]
        public void HeSkatesOnHisOwnInRealisticAndTheKnobsReachHim()
        {
            var r = new Rider(Flat.Ground, null);
            Apply(r);
            Assert.AreEqual(SkateTune.Real.ToString(), r.SkateTune.ToString());
            _options = Parsed("-autoSkate", "from=3");
            Apply(r);
            Assert.AreEqual((3.0, SkateTune.Real.Top), (r.SkateTune.From, r.SkateTune.Top));
            _options = Parsed("-autoSkate", "off");
            Apply(r);
            Assert.IsFalse(r.SkateTune.On);
            Assert.That(_warned, Is.Empty);
            _options = Parsed("-autoSkate", "sideways");
            Apply(r);
            Assert.AreEqual((true, 1), (r.SkateTune.On, _warned.Count), "his own numbers, and a warning");
            Set("jumpMode", "arcade");
            _options = Parsed();
            Apply(r);
            Assert.IsFalse(r.SkateTune.On, "Arcade skates on the button");
        }

        // ---------------------------------------------------------------- pumping

        [Test]
        public void HePumpsInRealisticAndTheKnobsReachHim()
        {
            var r = new Rider(Flat.Ground, null);
            Apply(r);
            Assert.AreEqual(PumpTune.Real.ToString(), r.PumpTune.ToString());
            _options = Parsed("-pump", "strength=2,pipe=1");
            Apply(r);
            Assert.AreEqual((2 * PumpTune.Real.Auto, 2 * PumpTune.Real.Timed), (r.PumpTune.Auto, r.PumpTune.Timed));
            _options = Parsed("-pump", "off");
            Apply(r);
            Assert.AreEqual((0.0, 0.0, 0.0), (r.PumpTune.Auto, r.PumpTune.Timed, r.PumpTune.Pipe));
            Assert.That(_warned, Is.Empty);
            _options = Parsed("-pump", "harder");
            Apply(r);
            Assert.AreEqual((PumpTune.Real.ToString(), 1), (r.PumpTune.ToString(), _warned.Count), "Realistic's numbers, and a warning");
            Assert.IsTrue(RideSettings.Reads("pump"), "from the console mid-ride too");
            Set("jumpMode", "arcade");
            _options = Parsed();
            Apply(r);
            Assert.AreEqual(0, r.PumpTune.Auto, "Arcade never pumps");
        }

        [TestCase(null, SpinBite.Quick), TestCase("quick", SpinBite.Quick), TestCase("soft", SpinBite.Soft)]
        [TestCase("a later build's word", SpinBite.Quick)]
        public void TheSpinsBiteFollowsItsRowAtOnce(string pick, SpinBite want)
        {
            var r = new Rider(Flat.Ground, null);
            if (pick != null) Set("spinBite", pick);
            Apply(r);
            Assert.AreEqual(want, r.SpinBite);
            Set("spinBite", "soft");
            Apply(r);
            Assert.AreEqual(SpinBite.Soft, r.SpinBite, "changed in the pause menu");
        }

        [Test]
        public void TheSpinOnTheSnowTakesItsKnobs()
        {
            var r = new Rider(Flat.Ground, null);
            Apply(r);
            Assert.AreSame(SpinTune.Real, r.SpinTune);
            _options = Parsed("-spin", "guard=5,flat=2,load=0.1,pull=3");
            Apply(r);
            Assert.AreEqual((5 * Tuning.D2R, 2.0, SpinTune.Real.Lead), (r.SpinTune.Guard, r.SpinTune.Flat, r.SpinTune.Lead));
            Assert.AreEqual((0.1, 3.0), (r.SpinTune.Load, r.SpinTune.Pull));
            Assert.IsTrue(RideSettings.Reads("spin"), "from the console mid-ride too");
        }

        [Test]
        public void TheWeightDelayFollowsItsSwitchAndSliderAtOnce()
        {
            var r = new Rider(Flat.Ground, null);
            Set("weightDelayTime", 0.6);
            Apply(r);
            Assert.AreEqual((EdgeTune.PushFor(0.6), EdgeTune.Real.Ankle), (r.EdgeTune.Push, r.EdgeTune.Ankle), "changed in the pause menu");
            Assert.That(r.EdgeTune.Push, Is.LessThan(EdgeTune.Real.Push), "longer is a softer push");
            _options = Parsed("-edge", "ankle=0.2");
            Apply(r);
            Assert.AreEqual((EdgeTune.PushFor(0.6), 0.2), (r.EdgeTune.Push, r.EdgeTune.Ankle), "the option wins only on what it gives");
            Set("weightDelay", false);
            _options = Parsed();
            Apply(r);
            Assert.AreSame(EdgeTune.Off, r.EdgeTune);
            _options = Parsed("-edge", "sideways");
            Apply(r);
            Assert.AreSame(EdgeTune.Off, r.EdgeTune, "a bad option leaves the switch in charge");
            _options = Parsed("-edge", "push=30");
            Apply(r);
            Assert.AreEqual(30, r.EdgeTune.Push, "a good one wins");
            _options = Parsed();
            Set("weightDelay", true);
            Set("weightDelayTime", EdgeTune.RealTime);
            Apply(r);
            Assert.AreSame(EdgeTune.Real, r.EdgeTune);
        }

        [Test]
        public void HisWeightFromEdgeToEdgeTakesItsKnobs()
        {
            var r = new Rider(Flat.Ground, null);
            Apply(r);
            Assert.AreSame(EdgeTune.Real, r.EdgeTune);
            _options = Parsed("-edge", "push=30,feet=0.5");
            Apply(r);
            Assert.AreEqual((30.0, EdgeTune.Real.Ankle, 0.5), (r.EdgeTune.Push, r.EdgeTune.Ankle, r.EdgeTune.Feet));
            _options = Parsed("-edge", "off");
            Apply(r);
            Assert.AreSame(EdgeTune.Off, r.EdgeTune);
            Assert.That(_warned, Is.Empty);
            _options = Parsed("-edge", "push=-1");
            Apply(r);
            Assert.AreEqual((EdgeTune.Real.ToString(), 1), (r.EdgeTune.ToString(), _warned.Count), "Realistic's numbers, and a warning");
            Assert.IsTrue(RideSettings.Reads("edge"), "from the console mid-ride too");
        }

        // ---------------------------------------------------------------- grind slow motion

        /// <summary>the seconds the ride and the trial run in a 0.1 s frame, well onto a rail</summary>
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
            r.Rail.Slowed = 1;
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

        sealed class Filmed : ICameraSubject
        {
            readonly IGround _ground;
            public Filmed(Rider rider, IGround ground) { Rider = rider; _ground = ground; }
            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift => false;
            public bool LiftAirborne => false;
            public bool Eye(out Float3 eye) { eye = default; return false; }
            public double GroundHeight(double x, double y) => _ground.groundHeight(x, y);
            public double BumpAt(double x, double y) => 0;
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) { z = vz = weight = 0; return false; }
            public Float3 TurnAboutUp(float degrees, Float3 v) => v; // no free look here
        }

        /// <summary>
        /// The slowest frame of a whole ride onto a 14 m rail and off its end, as a share of real time: the saved settings, the
        /// ride's own frame and the real grind camera
        /// </summary>
        double SlowestOverARail()
        {
            const double dt = 1 / 60.0, tan = 0.26;
            var store = new MemorySaveStore();
            _settings.Save(store);
            _settings = Settings.Load(store);
            var ground = ParkPlane.Falling(Math.Atan(tan) * 180 / Math.PI);
            var rail = JibShape.Build(JibType.Rail, JibProfile.Down, 14, 0, 40, 0, Math.Atan(tan) * 180 / Math.PI, -tan * 40);
            ground.Edits = new TerrainEdits();
            ground.Edits.Add(rail);
            var host = new FakeHost { Steps = true };
            host.FakeRide = new FakeRide(host.Log, ground);
            var modes = new RideModes(host);
            modes.Pick(Mode.free);
            modes.Place();
            var r = host.FakeRide.Rider;
            Apply(r);
            r.Jibs = new[] { rail };
            r.Surface.Groomed = 1;
            r.Reset(0, 20, 0);
            (r.Z, r.Vy, r.Vz) = (ground.groundHeight(0, 20), 9, -9 * tan);
            var camera = new ChaseCamera(new Filmed(r, ground), () => 0.5f) { GrindCam = SettingsRows.GrindCam(_settings) };
            camera.Snap(68);
            double least = 1;
            bool on = false;
            for (int i = 0; i < 600 && r.Y < 58; i++)
            {
                double before = host.Ridden;
                modes.Step(dt, new Input { Steer = r.Grinding ? Math.Clamp(-6 * r.Rail.Balance, -1, 1) : 0 }, false);
                least = Math.Min(least, (host.Ridden - before) / dt);
                on |= r.Grinding;
                camera.Update((float)dt, default, 68);
                host.CameraTimeScale = camera.TimeScale;
            }
            Assert.That(on, "he rode the rail");
            Assert.That(r.Y, Is.GreaterThan(54), "and off its end");
            return least;
        }

        [TestCase("off", true, 0.7), TestCase("light", true, 0.8), TestCase("strong", true, 0.5)]
        [TestCase("off", false, 1), TestCase("light", false, 0.8), TestCase("strong", false, 0.5)]
        public void WithTheGrindCameraTheSettingIsHowSlowItGets(string slowMotion, bool camera, double least)
        {
            Set("grindSlow", slowMotion);
            Set("grindCam", camera);
            Assert.That(SlowestOverARail(), Is.EqualTo(least).Within(0.02), "never the two multiplied, and one depth from the way in to the end");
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
        public void ANewPlayerRidesWithTheLineAssistAndOneWhoSwitchedItOffDoesNot()
        {
            double off = OffTheLine();
            _settings = Settings.Defaults();
            Assert.That(OffTheLine(), Is.LessThan(0.5 * off));
            Set("lineAssist", false);
            Assert.That(OffTheLine(), Is.EqualTo(off));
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

        // ---------------------------------------------------------------- the time trial's mode

        [TestCase(null, GhostStyle.Ice), TestCase("fire", GhostStyle.Fire), TestCase("smoke", GhostStyle.Shadow)]
        [TestCase("a later build's word", GhostStyle.Ice), TestCase("2", GhostStyle.Ice)]
        public void ChallengeIsTheSavedStyles(string style, GhostStyle want)
        {
            if (style != null) Set("ghostStyle", style);
            Assert.That(Ride.Challenge, Is.Null, "Speed until picked");
            Set("ghostAbilities", true);
            Assert.That(Ride.Challenge, Is.EqualTo(want));
        }

        [Test]
        public void TheStyleEndsARunOnlyInChallenge()
        {
            var host = new FakeHost();
            var modes = new RideModes(host);
            modes.Pick(Mode.trial);
            modes.Place();
            void ToTheTrial() => modes.Trial.setMode(Ride.JumpMode, null, Ride.Challenge);
            void Running()
            {
                ToTheTrial();
                modes.Trial.state = TrialState.running;
                modes.Trial.course = host.Courses[0];
            }
            Running();
            Set("ghostStyle", "fire");
            ToTheTrial();
            Assert.That(host.Cancels, Is.Empty, "Speed: a look, switched live");
            Set("ghostAbilities", true);
            ToTheTrial();
            Running();
            Set("ghostStyle", "heavenly");
            ToTheTrial();
            Assert.That(host.Cancels, Is.EqualTo(new[] { "Time trial mode changed", "Ghost style changed" }));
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
