using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Where TrackLayer lays sections and what shape: width, depth and tilt by slip, edge, snow and speed, the ski bands,
    /// rock gaps. A lane's log starts with a gap: the first section after any reset is a jump from nowhere.
    /// </summary>
    public class TrackLayerTests
    {
        const double EdgeFull = 55 * Math.PI / 180;

        /// <summary>a lane that records what it is given: a section, or null for a gap</summary>
        sealed class Lane : ITrackLane
        {
            public readonly List<TrackSection?> Log = new List<TrackSection?>();
            public void Add(in TrackSection section) => Log.Add(section);
            public void Gap() => Log.Add(null);
            public TrackSection Last
            {
                get
                {
                    var s = Log[Log.Count - 1];
                    Assert.That(s.HasValue, "the lane's last entry is a section");
                    return s.Value;
                }
            }
            public int Sections { get { int n = 0; foreach (var s in Log) if (s.HasValue) n++; return n; } }
        }

        /// <summary>flat snow at height 0, rock where `Rock` says</summary>
        sealed class Snow : ITrackGround
        {
            public Func<double, double, double> RockAt = (x, y) => 0;
            public Func<double, double, double> HeightAt = (x, y) => 0;
            public double Height(double x, double y) => HeightAt(x, y);
            public double[] Normal(double x, double y, double[] o) { o[0] = 0; o[1] = 0; o[2] = 1; return o; }
            public double Rock(double x, double y, double z) => RockAt(x, y);
            public (double Groomed, double Canopy) Cover(double x, double y) => (0.75, x < 0 ? 0.5 : 0.25);
        }

        Snow _snow;
        TrackLayer _layer;
        Lane[] _lanes;
        Rider _r;

        [SetUp]
        public void SetUp()
        {
            _snow = new Snow();
            _layer = new TrackLayer(_snow);
            Assert.That(_layer.SetDiscipline(Discipline.Board), "the first call builds the lanes");
            _lanes = new[] { new Lane() };
            _r = new Rider(new PlaneGround(0), null) { Vy = 10 };
        }

        void Ski()
        {
            Assert.That(_layer.SetDiscipline(Discipline.Ski));
            _lanes = new[] { new Lane(), new Lane() };
        }

        /// <summary>move the rider north by `dy` and lay</summary>
        void Lay(double dy = 0.5)
        {
            _r.Y += dy;
            _layer.Lay(_r, false, _lanes);
        }

        [Test]
        public void FlatBoardIsItsWidthAndTheGroomerGroove()
        {
            Lay();
            var s = _lanes[0].Last;
            Assert.That(s.HalfWidth, Is.EqualTo(0.13).Within(1e-6), "half the board's 0.26 m width");
            Assert.That(s.Depth, Is.EqualTo(TrackLayer.Depth).Within(1e-6));
            Assert.That(s.Tilt, Is.EqualTo(0));
            Assert.That((s.AcrossX, s.AcrossY), Is.EqualTo((1f, 0f)), "across the travel, to the right");
            Assert.That((s.X, s.Y, s.Z), Is.EqualTo((0.0, 0.5, 0.0)), "on the snow under the rider, pack metres");
        }

        /// <summary>the rider on the snow of a pipe at (s, u), riding `across` and `down` it (m/s)</summary>
        PipeFrame InPipe(PipeShape pipe, double s, double u, double across, double down)
        {
            var c = pipe.At(u);
            var f = pipe.FrameAt(c);
            _r.Pipe.Shape = pipe; _r.Pipe.S = s; _r.Pipe.U = u;
            pipe.Point(s, c.Across, c.Height, out _r.X, out _r.Y, out _r.Z);
            f.Velocity(across, down, out _r.Vx, out _r.Vy, out _r.Vz);
            _r.Normal[0] = f.Nx; _r.Normal[1] = f.Ny; _r.Normal[2] = f.Nz;
            return f;
        }

        static readonly PipeShape Pipe = PipeShape.Build(PipeSpec.Superpipe, 0, 0, 0, 0.6, 18);

        [Test]
        public void AWallTakesTheTrackInItsOwnPlane([Values(-11.0, 1.0, 11.0)] double u, [Values(0.0, 6.0)] double down)
        {
            _snow.RockAt = (x, y) => 1; // the hill under it
            var f = InPipe(Pipe, 40, u, 8, down);
            _layer.Lay(_r, false, _lanes);
            var s = _lanes[0].Last;
            Assert.That(s.InPipe);
            Assert.That((s.X, s.Y, s.Z), Is.EqualTo((_r.X, _r.Y, _r.Z)), "on the pipe, not on the hill's height there");
            Assert.That(s.AcrossX * f.Nx + s.AcrossY * f.Ny + s.AcrossZ * f.Nz, Is.EqualTo(0).Within(1e-6), "along the snow");
            Assert.That(s.AcrossX * _r.Vx + s.AcrossY * _r.Vy + s.AcrossZ * _r.Vz, Is.EqualTo(0).Within(1e-5), "square to the travel");
            Assert.That(f.Down(s.AcrossX, s.AcrossY, s.AcrossZ), Is.LessThan(0),
                "to his right: riding at the right wall, that is back up the pipe");
            Assert.That(s.Depth, Is.LessThan(TrackLayer.Depth), "hard snow");
        }

        [Test]
        public void StraightUpAWallTheTrackKeepsItsStep()
        {
            int laid = 0;
            for (double u = 8; u <= Pipe.LipU; u += 0.1, laid = _lanes[0].Sections)
            {
                InPipe(Pipe, 40, u, 8, 0);
                _layer.Lay(_r, false, _lanes);
            }
            Assert.That(laid, Is.EqualTo((Pipe.LipU - 8) / 0.5).Within(2));
            Assert.That(_lanes[0].Log.FindAll(s => s == null).Count, Is.EqualTo(1), "one line, after the gap it starts with");
        }

        [Test]
        public void TheTrackRunsOnInAndOutOfThePipeAndBreaksInTheAir()
        {
            InPipe(Pipe, 0.2, 0, 0, 10);
            _r.Pipe.Shape = null; // on the hill at its top
            _layer.Lay(_r, false, _lanes);
            InPipe(Pipe, 0.8, 0, 0, 10);
            _layer.Lay(_r, false, _lanes);
            InPipe(Pipe, 1.4, 0, 0, 10);
            _r.Pipe.Shape = null;
            _layer.Lay(_r, false, _lanes);
            Assert.That(_lanes[0].Log.ConvertAll(s => s?.InPipe), Is.EqualTo(new bool?[] { null, false, true, false }));
            _r.OnGround = false;
            _layer.Lay(_r, false, _lanes);
            Assert.That(_lanes[0].Log[4], Is.Null);
        }

        [Test]
        public void SideslipScrapesABoardLengthWideAndShallower()
        {
            _r.Slip = Math.PI / 2;
            Lay();
            var s = _lanes[0].Last;
            Assert.That(s.HalfWidth, Is.EqualTo(0.5 * 1.55).Within(1e-6), "L |sin slip|");
            Assert.That(s.Depth, Is.EqualTo(TrackLayer.Depth * 0.4).Within(1e-6), "scraping presses 60 % less");
            Assert.That(s.Polish, Is.EqualTo(1).Within(1e-6));
        }

        [Test]
        public void WideningGrowsHalfAMetrePerMetre()
        {
            Lay();
            _r.Slip = Math.PI / 2;
            Lay();
            Assert.That(_lanes[0].Last.HalfWidth, Is.EqualTo(0.13 + 0.5 * 0.5).Within(1e-6));
        }

        [Test]
        public void CommittedCarveIsADeeperKnifeCut()
        {
            _r.Edge = EdgeFull;
            Lay();
            var s = _lanes[0].Last;
            Assert.That(s.Tilt, Is.EqualTo(1).Within(1e-6));
            Assert.That(s.HalfWidth, Is.EqualTo(0.5 * 0.26 * 0.05).Within(1e-6), "the wedge collapsed to the knife cut");
            Assert.That(s.Depth, Is.EqualTo(TrackLayer.Depth * 1.3).Within(1e-6), "30 % deeper on full edge");
            _r.HardCarve = 1;
            Lay();
            Assert.That(_lanes[0].Last.Depth, Is.EqualTo(TrackLayer.Depth * 1.7).Within(1e-6), "a hard carve digs 40 % more");
        }

        [TestCase(0.3, 0.21)]
        [TestCase(1.0, TrackLayer.MaxDepth)]
        public void PowderIsSevenTenthsOfTheLooseDepthCapped(double loose, double depth)
        {
            _r.Snow.depth = loose;
            _r.Snow.powder = 1;
            Lay();
            Assert.That(_lanes[0].Last.Depth, Is.EqualTo(depth).Within(1e-6));
            Assert.That(_lanes[0].Last.Soft, Is.EqualTo(1));
        }

        [Test]
        public void SoftSnowKeepsTheWedge()
        {
            _r.Snow.depth = 0.3;
            _r.Edge = EdgeFull;
            Lay();
            Assert.That(_lanes[0].Last.Tilt, Is.EqualTo(0.3).Within(1e-6));
        }

        [Test]
        public void RockShallowsTheGroove()
        {
            _r.Surface.Rock = 0.6;
            Lay();
            Assert.That(_lanes[0].Last.Depth, Is.EqualTo(TrackLayer.Depth * 0.3).Within(1e-6));
        }

        [Test]
        public void TheRidgeOfPushedSnowFallsWithSpeed()
        {
            _r.Scrape = 1;
            _r.Vy = 2;
            Lay();
            float slow = _lanes[0].Last.Ridge;
            _r.Vy = 12;
            Lay();
            Assert.That(slow, Is.EqualTo(0.07 * (0.4 + 0.6 * (1 - 2 / 12.0)) * 0.6).Within(1e-6));
            Assert.That(_lanes[0].Last.Ridge, Is.EqualTo(0.07 * 0.4 * 0.6).Within(1e-6));
        }

        [Test]
        public void NothingUnderHalfAMetre()
        {
            Lay();
            Lay(0.3);
            Assert.That(_lanes[0].Sections, Is.EqualTo(1));
            Lay(0.3);
            Assert.That(_lanes[0].Sections, Is.EqualTo(2));
        }

        [Test]
        public void OffTheSnowGapsAndTheNextSectionIsLaidAtOnce()
        {
            Lay();
            _r.OnGround = false;
            Lay(0.1);
            Assert.That(_lanes[0].Log[2], Is.Null, "a gap in the air");
            _r.OnGround = true;
            Lay(0.1);
            Assert.That(_lanes[0].Sections, Is.EqualTo(2), "laid 0.2 m on: the step restarted");
        }

        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, true)]
        public void NoTrackOnALiftCrashedOrUnstrapped(bool riding, bool crashed, bool onFoot)
        {
            _r.Crashed = crashed ? 1 : 0;
            _r.IsOnFoot = onFoot;
            _r.Y += 0.5;
            _layer.Lay(_r, riding, _lanes);
            Assert.That(_lanes[0].Log, Is.EqualTo(new TrackSection?[] { null }));
        }

        [Test]
        public void AJumpPastSixMetresStartsAFreshTrack()
        {
            Lay();
            _r.Slip = Math.PI / 2;
            Lay(10);
            Assert.That(_lanes[0].Log[2], Is.Null, "a gap before the new track");
            Assert.That(_lanes[0].Last.HalfWidth, Is.EqualTo(0.5 * 1.55).Within(1e-6), "the width is not grown from the old track");
        }

        [Test]
        public void SlowTheDirectionHoldsAndAFreshStrokeTakesTheHeading()
        {
            Lay();
            _r.Vy = 0; _r.Vx = 0.5;
            Lay();
            Assert.That((_lanes[0].Last.AcrossX, _lanes[0].Last.AcrossY), Is.EqualTo((1f, 0f)), "under 1 m/s the velocity is noise");
            var fresh = new TrackLayer(_snow);
            fresh.SetDiscipline(Discipline.Board);
            var lane = new Lane();
            _r.Vx = 0; _r.Heading = Math.PI / 2;
            fresh.Lay(_r, false, new[] { lane });
            Assert.That(lane.Last.AcrossX, Is.EqualTo(0).Within(1e-6));
            Assert.That(lane.Last.AcrossY, Is.EqualTo(-1).Within(1e-6), "heading east: across is south");
        }

        /// <summary>each writer of Rider.Edge (a turn-round flip, on foot 0, a washout x0.3, a replay restore) is smoothed</summary>
        [TestCase(-1, 0.5)]
        [TestCase(0, 0.5)]
        [TestCase(0.3, 0.5)]
        [TestCase(-1, 4)]
        public void TheTiltSlidesAcrossWhenTheEdgeChanges(double to, double moved)
        {
            _r.Edge = EdgeFull;
            Lay();
            _r.Edge = to * EdgeFull;
            Lay(moved);
            double want = 1 + (to - 1) * (1 - Math.Exp(-moved / 1.2));
            Assert.That(_lanes[0].Last.Tilt, Is.EqualTo(want).Within(1e-6));
            Assert.That(_lanes[0].Last.Tilt, Is.InRange(Math.Min(to, 1), Math.Max(to, 1)));
        }

        [Test]
        public void SkisCutTwoLanes()
        {
            Ski();
            Lay();
            Assert.That(_lanes[0].Last.X, Is.EqualTo(-0.12).Within(1e-9));
            Assert.That(_lanes[1].Last.X, Is.EqualTo(0.12).Within(1e-9));
            Assert.That(_lanes[0].Last.HalfWidth, Is.EqualTo(0.05).Within(1e-6));
        }

        [Test]
        public void SkiBandsMergeAtOverlapAndSplitAtEightyPercent()
        {
            Ski();
            Lay();
            // half 0.05 + 0.05 skid * dig = 0.10: between 80 % of the 0.12 spread and the spread
            _r.Skid = 1; _r.BrakeAmt = 1;
            Lay();
            Assert.That(_lanes[1].Sections, Is.EqualTo(2), "under the spread: still two bands");
            _r.Skid = 0; _r.BrakeAmt = 0; _r.Slip = 0.2;
            Lay();
            Assert.That(_lanes[0].Log[_lanes[0].Log.Count - 2], Is.Null, "lane 0 gaps as the bands merge");
            Assert.That(_lanes[1].Log[_lanes[1].Log.Count - 1], Is.Null, "lane 1 gaps while merged");
            double gc = Math.Cos(0.2), spread = 0.12 * gc;
            double half = 0.5 * (1.7 * Math.Sin(0.2) + 0.1 * gc);
            Assert.That(_lanes[0].Last.HalfWidth, Is.EqualTo(half + spread).Within(1e-6), "one band over both");
            Assert.That(_lanes[0].Last.X, Is.EqualTo(0).Within(1e-9), "centred on the rider");
            _r.Slip = 0; _r.Skid = 1; _r.BrakeAmt = 1;
            Lay();
            Assert.That(_lanes[1].Log[_lanes[1].Log.Count - 1], Is.Null, "over 80 % of the spread: still merged");
            _r.Skid = 0; _r.BrakeAmt = 0;
            Lay();
            Assert.That(_lanes[0].Log[_lanes[0].Log.Count - 2], Is.Null, "lane 0 gaps as the bands split");
            Assert.That(_lanes[1].Log[_lanes[1].Log.Count - 1].HasValue, "two bands again");
        }

        [TestCase(0.6, null)]
        [TestCase(0.4, 0.5)]
        [TestCase(0.2, 1.0)]
        public void RockTheTerrainShowsGapsOrPartFills(double rock, double? fill)
        {
            _snow.RockAt = (x, y) => rock;
            Lay();
            if (fill == null) Assert.That(_lanes[0].Sections, Is.Zero, "no groove on rock");
            else Assert.That(_lanes[0].Last.Fill, Is.EqualTo(fill.Value).Within(1e-6));
        }

        [Test]
        public void ADisciplineChangeReseedsTiltAndWidth()
        {
            _r.Edge = EdgeFull;
            Lay();
            Ski();
            Assert.That(_layer.SetDiscipline(Discipline.Ski), Is.False, "the same discipline keeps its lanes");
            _r.Edge = -EdgeFull;
            Lay();
            Assert.That(_lanes[0].Last.Tilt, Is.EqualTo(-1).Within(1e-6), "the raw tilt, not smoothed from the board's");
            _r.Edge = 0;
            _r.Slip = Math.PI / 2;
            Ski2Board();
            Lay();
            Assert.That(_lanes[0].Last.HalfWidth, Is.EqualTo(0.5 * 1.55).Within(1e-6), "the raw width, not grown from the last");
        }

        /// <summary>which say where the cut runs over ice, as the ground beside it has them</summary>
        [Test]
        public void EverySectionCarriesTheCoverOfItsOwnSpot()
        {
            Ski();
            Lay();
            var boots = new[] { new Lane(), new Lane() };
            _r.IsOnFoot = true; _r.SlipT = 1;
            _layer.BootSkid(_r, boots);
            foreach (var pair in new[] { _lanes, boots })
            {
                Assert.That((pair[0].Last.Groomed, pair[0].Last.Canopy), Is.EqualTo((0.75f, 0.5f)), "the left one");
                Assert.That((pair[1].Last.Groomed, pair[1].Last.Canopy), Is.EqualTo((0.75f, 0.25f)), "the right one");
            }
        }

        void Ski2Board()
        {
            Assert.That(_layer.SetDiscipline(Discipline.Board));
            _lanes = new[] { new Lane() };
        }

        [Test]
        public void ClearStartsFreshTracks()
        {
            Lay();
            _layer.Clear();
            _r.Slip = Math.PI / 2;
            Lay(0.1);
            Assert.That(_lanes[0].Sections, Is.EqualTo(2), "laid 0.1 m on");
            Assert.That(_lanes[0].Last.HalfWidth, Is.EqualTo(0.5 * 1.55).Within(1e-6));
        }

        [Test]
        public void SlippingBootsDragAGrooveEach()
        {
            var boots = new[] { new Lane(), new Lane() };
            _r.IsOnFoot = true; _r.SlipT = 1; _r.Sink = 0.1;
            _layer.BootSkid(_r, boots);
            Assert.That(boots[0].Last.X, Is.EqualTo(-0.11).Within(1e-9), "the left boot, heading north");
            Assert.That(boots[1].Last.X, Is.EqualTo(0.11).Within(1e-9));
            Assert.That(boots[0].Last.Depth, Is.EqualTo(0.07).Within(1e-6), "0.7 of the sink");
            Assert.That(boots[0].Last.HalfWidth, Is.EqualTo(0.07f));
            _r.Y += 0.2;
            _layer.BootSkid(_r, boots);
            Assert.That(boots[0].Sections, Is.EqualTo(1), "under 0.25 m: nothing");
            _r.SlipT = 0;
            _layer.BootSkid(_r, boots);
            Assert.That(boots[0].Log[2], Is.Null);
            Assert.That(boots[1].Log[2], Is.Null);
        }

        [Test]
        public void ABootOverNoGroundIsSkipped()
        {
            var boots = new[] { new Lane(), new Lane() };
            _snow.HeightAt = (x, y) => x < 0 ? double.NaN : 0;
            _r.IsOnFoot = true; _r.SlipT = 1;
            _layer.BootSkid(_r, boots);
            Assert.That(boots[0].Sections, Is.Zero);
            Assert.That(boots[1].Sections, Is.EqualTo(1));
        }
    }
}
