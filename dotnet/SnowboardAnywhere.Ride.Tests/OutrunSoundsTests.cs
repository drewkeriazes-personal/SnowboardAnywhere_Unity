using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>Outrun heard through the shipped mode flow (TS OutrunMode's chase calls): beeps, whoosh, chase, music back.</summary>
    public class OutrunSoundsTests
    {
        const double Dt = 0.1; // the most a frame steps

        FakeHost _host;
        RideModes _modes;

        [SetUp]
        public void SetUp()
        {
            _host = new FakeHost();
            _modes = new RideModes(_host);
            _modes.Pick(Mode.outrun);
            _modes.Place();
        }

        List<object[]> Log => _host.Chase.Log;

        static bool Tone(object[] e, double freq) => (string)e[0] == "tone" && (double)e[2] == freq;

        void StepUntil(System.Func<bool> done, int max = 1000)
        {
            for (int i = 0; i < max && !done(); i++) _modes.Step(Dt, new Input(), false);
        }

        [Test]
        public void ThreeBeepsThenTheGo()
        {
            Log.Clear();
            StepUntil(() => _modes.Outrun.phase != OutrunPhase.countdown);
            _modes.Step(Dt, new Input(), false);
            Assert.That(Log.Count(e => Tone(e, 880)), Is.EqualTo(3), "3, 2, 1");
            Assert.That(Log.Count(e => Tone(e, 1320)), Is.EqualTo(1), "go, once");
            StepUntil(() => _modes.Outrun.phase == OutrunPhase.chase);
            Assert.That(Log.Count(e => Tone(e, 1320)), Is.EqualTo(1), "the head start beeps no more");
        }

        [Test]
        public void TheChaseIsHeard()
        {
            StepUntil(() => _modes.Outrun.phase == OutrunPhase.chase);
            _modes.Step(Dt, new Input(), false);
            Assert.That(Log.Any(e => (string)e[0] == "roar" && (string)e[1] == "wake"), "it wakes with a roar");
            StepUntil(() => _host.Music.Calls.Count > 0, 100);
            Assert.That(_host.Music.Calls.First(), Does.StartWith("stage"), "closing in moves the music stage");
            Assert.That(_host.Chase.Layers[2], Is.GreaterThan(0), "the drone is up from 300 m");
        }

        [Test]
        public void TheBoostWhooshesOnlyWhenItBoosts()
        {
            StepUntil(() => _modes.Outrun.phase == OutrunPhase.chase);
            Log.Clear();
            _modes.BoostKey();
            Assert.That(Log, Is.Empty, "no adrenaline, no boost, no whoosh");
            _modes.Outrun.adrenaline = Outrun.BOOST_COST;
            _modes.BoostKey();
            Assert.That(Log.Single()[0], Is.EqualTo("burst"));
            Assert.That(Log.Single()[3], Is.EqualTo(500.0), "the whoosh");
        }

        [Test]
        public void EveryEndBringsTheMusicBack()
        {
            StepUntil(() => _modes.Outrun.phase == OutrunPhase.chase);
            _host.Music.Calls.Clear();
            _modes.Restart();
            Assert.That(_host.Music.Calls, Is.EqualTo(new[] { "resume" }), "a restart: once, and the new run's start doesn't again");
            _host.Music.Calls.Clear();
            _modes.ToFreeRide();
            Assert.That(_host.Music.Calls, Is.EqualTo(new[] { "resume" }), "Stop the chase");
            _modes.RideOutrun();
            _host.Music.Calls.Clear();
            _modes.End();
            Assert.That(_host.Music.Calls, Is.EqualTo(new[] { "resume" }), "Quit");
        }
    }
}

namespace SnowboardAnywhere.Ride.Tests
{
    using SnowboardAnywhere.Game.Audio.Chase;

    /// <summary>The out of bounds yeti heard (TS YetiEgg's chase calls).</summary>
    public class YetiSoundsTests
    {
        [Test]
        public void ItsStepsOnceAndTheGiveUpRoar()
        {
            var chase = new ChaseAudio(48000, new Rng(4).next, null) { Log = new List<object[]>() };
            var sounds = new YetiSounds(chase, null);
            var sim = new Outrun(Flat.Ground, new Pack.Features(), "test", NoLifts.Instance, new MemorySaveStore());
            sounds.Woke();
            Assert.That(chase.Log[0][1], Is.EqualTo("wake"));
            var m = new MonsterState { id = 1, dist = 40 };
            sim.events.Add(new OutrunEvent { kind = OutrunEventKind.footfall, m = m });
            sim.events.Add(new OutrunEvent { kind = OutrunEventKind.spawn, m = m });
            chase.Log.Clear();
            sounds.Frame(sim);
            Assert.That(chase.Log.Select(e => (string)e[0]), Is.EqualTo(new[] { "burst", "tone" }),
                "a footfall; the spawn is Outrun's news, not the yeti's");
            sounds.Ended(sim, false);
            Assert.That(chase.Log.Count, Is.EqualTo(2), "heard once, and caught or moved ends it silently");
            sim.events.Add(new OutrunEvent { kind = OutrunEventKind.footfall, m = m });
            sounds.Ended(sim, true);
            Assert.That(chase.Log.Skip(2).Select(e => e[0] is "roar" ? $"roar {e[1]}" : (string)e[0]),
                Is.EqualTo(new[] { "burst", "tone", "roar giveup", "burst", "burst" }), "the ending frame's step, then the give-up roar");
        }
    }
}
