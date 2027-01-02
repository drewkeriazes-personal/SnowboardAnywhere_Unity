using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>the snow readout: the kind of snow, its depth, what it is doing, and what stays while he is in the air</summary>
    public sealed class SnowReadoutTests
    {
        const double Dt = 1.0 / 60, Inch = 0.0254;
        SnowReadoutState _s;
        Rider _r;

        [SetUp]
        public void Start()
        {
            _s = new SnowReadoutState();
            _r = new Rider(new PlaneGround(0), null) { Speed = 15, SlopeDeg = 20, OnGround = true };
            _r.Surface.Groomed = 1;
        }

        void Lie(SnowKind kind, double depth)
        {
            _r.Snow.kind = kind; _r.Snow.depth = depth;
            _r.Snow.powder = kind == SnowKind.powder ? 1 : 0;
        }

        void Ride(double seconds, bool metric = false) { for (double t = 0; t < seconds; t += Dt) _s.Update(Dt, _r, metric); }

        [Test]
        public void SaysTheSnowItsDepthAndWhatItDoes()
        {
            Lie(SnowKind.powder, 14 * Inch);
            Ride(Dt);
            Assert.That((_s.Name, _s.Depth, _s.Unit, _s.Doing), Is.EqualTo(("POWDER", 14, "in", "floating")), "at once");
            Ride(Dt, metric: true);
            Assert.That((_s.Depth, _s.Unit), Is.EqualTo((36, "cm")));
            Lie(SnowKind.groomed, 1 * Inch);
            Ride(3);
            Assert.That((_s.Name, _s.Depth, _s.Doing), Is.EqualTo(("GROOMED", 1, "")), "a groomer has a depth too, and nothing to say");
        }

        [Test]
        public void SaysTheSlopeAndTheAltitudeWhichGoesOnInTheAir()
        {
            Lie(SnowKind.groomed, 1 * Inch);
            _r.Z = 3419;
            Ride(Dt);
            Assert.That((_s.Slope, _s.Altitude), Is.EqualTo((20, "11,217 ft")));
            _r.OnGround = false; _r.SlopeDeg = 45; _r.Z = 3409;
            Ride(1);
            Assert.That((_s.Slope, _s.Altitude), Is.EqualTo((20, "11,184 ft")));
            Ride(Dt, metric: true);
            Assert.That(_s.Altitude, Is.EqualTo("3409 m"), "a change of units is at once");
        }

        [Test]
        public void AStripOfOtherSnowIsNotNamed()
        {
            Lie(SnowKind.groomed, 1 * Inch);
            Ride(1);
            Lie(SnowKind.ice, 0);
            Ride(Conditions.HOLD - 0.1);
            Assert.That(_s.Name, Is.EqualTo("GROOMED"));
            Ride(0.2);
            Assert.That(_s.Name, Is.EqualTo("ICE"));
        }

        [Test]
        public void TheDepthHoldsStillBetweenTwoNumbers()
        {
            Lie(SnowKind.powder, 14 * Inch);
            Ride(1);
            for (int i = 0; i < 300; i++)
            {
                Lie(SnowKind.powder, (i % 40 < 20 ? 14.3 : 14.58) * Inch);
                Ride(Dt);
                Assert.That(_s.Depth, Is.EqualTo(14));
            }
        }

        [Test]
        public void TheLastSnowStaysInTheAirAndANewSessionForgetsIt()
        {
            Lie(SnowKind.powder, 14 * Inch);
            Ride(1);
            _r.OnGround = false;
            Lie(SnowKind.ice, 0);
            Ride(2);
            Assert.That((_s.Name, _s.Depth), Is.EqualTo(("POWDER", 14)));
            _s.Clear();
            Assert.That(_s.Name, Is.Empty);
            _r.OnGround = true;
            Ride(Dt);
            Assert.That((_s.Name, _s.Depth), Is.EqualTo(("ICE", 0)), "and the next shows at once");
        }

        [Test]
        public void TheLineLeavesOutWhatHasItsOwnPlace()
        {
            Lie(SnowKind.powder, 14 * Inch);
            var stats = new RunStats(new Features(), new MemorySaveStore());
            string Line(HudStats st) => HudText.Line(_r, stats, false, new Conditions(), 0, st);
            Assert.That(Line(new HudStats { fps = 60 }), Does.Contain("Powder 14 in").And.Contain("60 fps"));
            Assert.That(Line(new HudStats { fps = 60, chunks = 12, snowApart = true, fpsApart = true }),
                Does.Not.Contain("Powder").And.Not.Contain("fps").And.Not.Contain("slope").And.Contain("12 chunks"));
            Assert.That(Line(new HudStats { chunks = 12, quiet = true, snowApart = true }), Is.Empty, "no run, no row");
            Assert.That(Line(new HudStats { fps = 60, fpsApart = true, debug = true }), Does.Contain("60 fps"), "-debug keeps it");
        }

        [Test]
        public void NewSnowIsNoNewsForTheLineOnceItHasAReadout()
        {
            Lie(SnowKind.powder, 14 * Inch);
            _r.Surface.Moguls = 1;
            var stats = new RunStats(new Features(), new MemorySaveStore());
            var m = RideMoment.Of(_r, stats, default, snowApart: true);
            Assert.That((m.Snow, m.Moguls), Is.EqualTo((default(SnowKind), false)));
        }
    }
}
