using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using Buildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the buildings as drawn, over whole packs: sound meshes that stand where the ride thinks, at a bounded cost</summary>
    [TestFixture("vail")]
    [TestFixture("breckenridge")]
    [TestFixture("bigsky")]
    public sealed class BuildingLookTests
    {
        /// <summary>
        /// what a building cost on average before they were dressed, triangles in its cell. A building, not the pack: builds of one
        /// pack hold different numbers of buildings (Big Sky's 1,190 to 1,367), but this stays within 1.2% between them
        /// </summary>
        static readonly Dictionary<string, double> Before = new Dictionary<string, double>
        {
            ["vail"] = 146.7, ["breckenridge"] = 112.4, ["bigsky"] = 128.7,
        };

        readonly string _slug;
        Features _features;
        BuildingMesh _town;
        List<BuildingCell> _cells;

        public BuildingLookTests(string slug) => _slug = slug;

        BuildingMesh Town(Features f) => new BuildingMesh(f.Buildings, Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts)),
            Repo.Contract.BigLodge, BuildingDress.RegionOf(_slug));

        [OneTimeSetUp]
        public void Build()
        {
            _features = BuiltTests.Pack(_slug);
            _town = Town(_features);
            _cells = _town.Cells();
        }

        /// <summary>a building's parts about its own first corner: all of it, the pieces Low leaves out, and the woodwork</summary>
        static (BuiltMesh whole, BuiltMesh shapes, BuiltMesh near) Parts(BuildingPlan p)
        {
            BuiltMesh whole = new BuiltMesh(), shapes = new BuiltMesh(), near = new BuiltMesh();
            var origin = Corner(p);
            new BuildingKit(p, whole, origin).Whole(shapes);
            new BuildingKit(p, near, origin).Near();
            return (whole, shapes, near);
        }

        static (double x, double y, double z) Corner(BuildingPlan p) => (p.Points[0][0], p.Points[0][1], p.Ground);

        static string Name(BuildingPlan p) => FormattableString.Invariant($"the {p.Style} at {p.Points[0][0]:F0}, {p.Points[0][1]:F0}");

        [Test]
        public void EveryBuildingIsSound()
        {
            foreach (var c in _cells) BuiltTests.Sound(c.Mesh, $"cell {c.Key}");
            foreach (var p in _town.Plans)
            {
                var near = Parts(p).near;
                if (near.Tri.Count > 0) BuiltTests.Sound(near, Name(p) + "'s woodwork");
            }
        }

        [Test]
        public void WallsFaceOutAndSnowFacesUp()
        {
            int upright = 0, inward = 0;
            foreach (var p in _town.Plans)
            {
                var m = Parts(p).whole;
                for (int i = 0; i < m.Pos.Count; i++)
                    if (BuiltTests.Made(m, i) == Surface.Snow && m.Nrm[i].Y < -0.01f) Assert.Fail($"{Name(p)}: snow under its roof");
                for (int i = 0; i + 3 < m.Walls.Count; i++)
                {
                    if (!(m.Walls[i].Bay > 0)) continue;
                    var at = (m.Pos[i] + m.Pos[i + 2]) * 0.5f - m.Nrm[i] * 0.03f; // a hand's breadth into the house
                    if (!p.Canopy && at.Y < p.Height && Buildings.polyDist(p.Points.ToArray(), at.X + p.Points[0][0],
                        at.Z + p.Points[0][1]) > 1e-3) Assert.Fail($"{Name(p)}: a wall faces into the house");
                    i += 3;
                }
                if (!p.Flat) continue;
                // a level roof's edges are upright and go all the way round, so they look away from the footprint, but
                // for the few in a notch, which look at its other side
                for (int t = 0; t < m.Tri.Count; t += 3)
                {
                    var n = m.Nrm[m.Tri[t]];
                    if (Math.Abs(n.Y) > 0.01f) continue;
                    var at = (m.Pos[m.Tri[t]] + m.Pos[m.Tri[t + 1]] + m.Pos[m.Tri[t + 2]]) * (1 / 3f);
                    double Away(float step) => Buildings.polyDist(p.Points.ToArray(), at.X + n.X * step + p.Points[0][0],
                        at.Z + n.Z * step + p.Points[0][1]);
                    upright++;
                    if (Away(0.02f) < Away(-0.02f) - 1e-4) inward++;
                }
            }
            TestContext.Out.WriteLine($"{inward} of {upright} upright faces on level roofs look at a wall");
            Assert.That(inward, Is.LessThan(0.03 * upright), "level roofs' edges face into the house");
        }

        [Test]
        public void NothingHangsWhereARiderWouldMeetIt()
        {
            var low = new List<string>();
            foreach (var p in _town.Plans)
            {
                if (p.Canopy) continue;
                var (whole, shapes, near) = Parts(p);
                double lowest = 2;
                string what = null;
                foreach (var m in new[] { whole, shapes, near })
                    for (int i = 0; i < m.Pos.Count; i++)
                    {
                        var v = m.Pos[i];
                        // within a hand of the wall a rider's own width stops him first
                        if (v.Y > lowest || Off(p.Points, v.X + p.Points[0][0], v.Z + p.Points[0][1]) < 0.25) continue;
                        lowest = v.Y;
                        what = $"{Name(p)}: {BuiltTests.Made(m, i)} {v.Y:F2} m over the ground, out past the wall";
                    }
                if (what != null) low.Add(what);
            }
            Assert.That(low, Is.Empty);
        }

        /// <summary>a hut under a tall ridge is a spire: what was measured is the tree beside it</summary>
        [Test]
        public void NoRoofIsSteeperThanAnAFrame()
        {
            var spires = _town.Plans.Where(p => !p.Flat && p.Rise > p.Box.Half * Math.Sqrt(3) + 1e-9)
                .Select(p => $"{Name(p)}: {p.Rise:F1} m of roof on {2 * p.Box.Half:F1} m").ToList();
            Assert.That(spires, Is.Empty);
        }

        /// <summary>the rider lands on a flat roof as a deck at its top, with nothing on it to hit</summary>
        [Test]
        public void AFlatRoofsSnowIsTheDeckTheRiderStandsOn()
        {
            int flat = 0;
            foreach (var p in _town.Plans)
            {
                if (p.Canopy || !p.Flat) continue;
                flat++;
                var (whole, shapes, near) = Parts(p);
                Assert.That(whole.Pos.Max(v => v.Y), Is.EqualTo(p.Height).Within(1e-3), Name(p));
                foreach (var m in new[] { shapes, near })
                    if (m.Pos.Count > 0) Assert.That(m.Pos.Max(v => v.Y), Is.LessThan(p.Height), Name(p));
            }
            Assert.That(flat, Is.GreaterThan(100));
        }

        /// <summary>a wall's windows are drawn from its uv, so a whole number of bays must fit it and its corners agree</summary>
        [Test]
        public void EveryWallHoldsAWholeNumberOfBays()
        {
            int walls = 0;
            foreach (var c in _cells)
            {
                var m = c.Mesh;
                for (int i = 0; i + 3 < m.Walls.Count; i++)
                {
                    var w = m.Walls[i];
                    if (!(w.Bay > 0)) continue;
                    walls++;
                    for (int k = 1; k < 4; k++) Assert.That(m.Walls[i + k], Is.EqualTo(w));
                    Assert.That((float)(w.Bay * w.Bays), Is.EqualTo(m.Uv[i + 1].u).Within(0.01), "the bays fill the wall");
                    i += 3; // the rest of this quad
                    Assert.That(w.Code, Is.LessThan(2048), "a half float holds it exactly");
                    Assert.That(w.Ends, Is.LessThan(2048), "a half float holds it exactly");
                    if (w.Kind == FacadeKind.None || w.Kind == FacadeKind.Railing) continue;
                    var (half, foot, head, around) = w.Opening(0, 1);
                    if (half + around > w.Bay / 2 + 1e-6) Assert.Fail($"{w.Kind}: a {w.Bay:F2} m bay is too narrow for its window");
                    if (head < foot + 0.4) Assert.Fail($"{w.Kind}: no room for a window in a {w.High:F2} m storey");
                }
            }
            Assert.That(walls, Is.GreaterThan(1000));
        }

        [Test]
        public void LowLeavesOutTheBalconiesAndChimneys()
        {
            foreach (var c in _cells)
            {
                Assert.That(c.Plain % 3, Is.EqualTo(0));
                Assert.That(c.Plain, Is.InRange(1, c.Mesh.Tri.Count));
                for (int t = 0; t < c.Plain; t++)
                {
                    int v = c.Mesh.Tri[t];
                    if (v < c.Mesh.Walls.Count && c.Mesh.Walls[v].Kind == FacadeKind.Railing) Assert.Fail($"{c.Key}: a balcony on Low");
                }
            }
            Assert.That(_cells.Sum(c => c.Plain), Is.LessThan(_cells.Sum(c => c.Mesh.Tri.Count)));
        }

        [Test]
        public void ACellsRailingsComeLast()
        {
            foreach (var c in _cells)
            {
                Assert.That(c.Solid, Is.InRange(c.Plain, c.Mesh.Tri.Count));
                for (int t = 0; t < c.Mesh.Tri.Count; t++)
                {
                    int v = c.Mesh.Tri[t];
                    bool railing = v < c.Mesh.Walls.Count && c.Mesh.Walls[v].Kind == FacadeKind.Railing;
                    if (railing != t >= c.Solid) Assert.Fail($"{c.Key}: index {t} of {c.Solid}");
                }
            }
            Assert.That(_cells.Any(c => c.Solid < c.Mesh.Tri.Count), "a balcony somewhere");
        }

        [Test]
        public void ABuildingLooksTheSameWhateverOrderThePackListsItIn()
        {
            var first = _town.Plans.ToDictionary(p => (p.Points[0][0], p.Points[0][1], p.Points[1][0]), p => p.Dress);
            var turned = BuiltTests.Pack(_slug);
            turned.Buildings.Reverse();
            int walls = 0;
            foreach (var p in Town(turned).Plans)
            {
                var was = first[(p.Points[0][0], p.Points[0][1], p.Points[1][0])];
                Assert.That((p.Dress.Wall, p.Dress.Paint, p.Dress.Bay, p.Dress.Upper), Is.EqualTo((was.Wall, was.Paint, was.Bay,
                    was.Upper)), Name(p));
                walls++;
            }
            Assert.That(walls, Is.EqualTo(_town.Plans.Count));
            Assert.That(_town.Plans.Select(p => (p.Dress.Wall.R, p.Dress.Wall.G, p.Dress.Wall.B)).Distinct().Count(),
                Is.GreaterThan(8), "every building the same colour");
        }

        [Test]
        public void TheCellsAndTheWoodworkCostWhatThePlanAllows()
        {
            double each = _cells.Sum(c => c.Mesh.Tri.Count / 3) / (double)_town.Plans.Count;
            Assert.That(each, Is.LessThan(1.6 * Before[_slug]), "triangles a building in the cells");
            var tiles = _town.Binned(BuildingMesh.TileSize).Select(b => (at: _town.Middle(b.key, BuildingMesh.TileSize),
                n: BuildingMesh.Near(b.plans, _town.Middle(b.key, BuildingMesh.TileSize)).Tri.Count / 3)).ToList();
            foreach (var (at, _) in tiles)
            {
                var round = tiles.Where(t => Geom2D.Length(t.at.x - at.x, t.at.y - at.y) < NearTiles.Shown).ToList();
                Assert.That(round.Count, Is.LessThanOrEqualTo(21), "draws all the way round the camera");
                Assert.That(round.Sum(t => t.n), Is.LessThan(180000), "triangles all the way round the camera");
            }
        }

        static double Off(IReadOnlyList<double[]> pts, double x, double y)
        {
            double best = double.PositiveInfinity;
            for (int i = 0; i < pts.Count; i++)
            {
                double[] a = pts[i], b = pts[(i + 1) % pts.Count];
                double ex = b[0] - a[0], ey = b[1] - a[1], l2 = ex * ex + ey * ey;
                double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((x - a[0]) * ex + (y - a[1]) * ey) / l2));
                best = Math.Min(best, Geom2D.Length(x - a[0] - t * ex, y - a[1] - t * ey));
            }
            return best;
        }
    }

    /// <summary>which squares of woodwork the camera has round it, and the shader's twin of a window's measures</summary>
    public sealed class NearTilesTests
    {
        const double Size = BuildingMesh.TileSize;

        /// <summary>a row of houses 40 m apart along x</summary>
        static NearTiles Row(int houses)
        {
            var all = Enumerable.Range(0, houses).Select(i => new BuildingFeature
            {
                Kind = "house", ZBase = 10, Height = 6,
                Points = new[] { new[] { i * 40.0, 0 }, new[] { i * 40.0 + 12, 0 }, new[] { i * 40.0 + 12, 10 }, new[] { i * 40.0, 10 } },
            }).ToList();
            return new NearTiles(new BuildingMesh(all, new Dictionary<BuildingFeature, Shelter>(), Repo.Contract.BigLodge,
                BuildingRegion.Vail));
        }

        [Test]
        public void EverySquareIsAskedForOnceBeforeItShows()
        {
            var near = Row(100);
            List<(int x, int y)> build = new List<(int, int)>(), drop = new List<(int, int)>();
            var held = new HashSet<(int, int)>();
            // 30 m a frame, faster than any ride
            for (double x = 0; x < 4000; x += 30)
            {
                near.Follow(x, 0, build, drop);
                foreach (var k in drop) Assert.That(held.Remove(k), $"{k} dropped twice");
                foreach (var k in build) Assert.That(held.Add(k), $"{k} asked for twice");
                for (int i = 0; i < 64; i++)
                {
                    double away = Geom2D.Length((i + 0.5) * Size - x, 0.5 * Size);
                    if (away < NearTiles.Shown && i * Size < 3960) Assert.That(near.Holds((i, 0)), $"square {i} is missing at {x}");
                    if (away > 400) Assert.That(!near.Holds((i, 0)), $"square {i} is kept at {x}");
                }
            }
            near.Follow(double.NaN, 0, build, drop);
            Assert.That(build.Count + drop.Count, Is.Zero, "a camera nowhere");
        }

        [Test]
        public void TheNearestIsBuiltFirstAndLowStartsOver()
        {
            var near = Row(20);
            List<(int x, int y)> build = new List<(int, int)>(), drop = new List<(int, int)>();
            near.Follow(400, 20, build, drop);
            Assert.That(build[0], Is.EqualTo((6, 0)));
            int n = build.Count;
            near.Clear();
            near.Follow(400, 20, build, drop);
            Assert.That(build.Count, Is.EqualTo(n), "asked for again after Low");
        }

        /// <summary>a resort nobody studied, and a building the map knows no height of</summary>
        [TestCase(0)]
        [TestCase(double.NaN)]
        public void AnUnknownResortAndHeightStillBuild(double height)
        {
            var region = BuildingDress.RegionOf("a-new-resort");
            Assert.That(region, Is.EqualTo(BuildingRegion.Mixed));
            var b = new BuildingFeature
            {
                Kind = null, ZBase = 10, Height = height,
                Points = new[] { new[] { 0.0, 0 }, new[] { 0.0, 10 }, new[] { 14.0, 10 }, new[] { 14.0, 0 }, new[] { 0.0, 0 } },
            };
            var town = new BuildingMesh(new[] { b }, new Dictionary<BuildingFeature, Shelter>(), Repo.Contract.BigLodge, region);
            Assert.That(town.Plans.Single().Height, Is.EqualTo(5));
            BuiltTests.Sound(town.Cells().Single().Mesh, "its cell");
        }

        /// <summary>a shutter lies against its window's surround, and neither draws the edge between them; all others are drawn</summary>
        [TestCase(FacadeKind.Casement, 24)]
        [TestCase(FacadeKind.Shuttered, 28)]
        public void TheWoodworkDrawsNoEdgeNobodyCanSee(FacadeKind upper, int each)
        {
            // an L: a level roof, so no chimney pot is counted with the joinery
            BuildingPlan House(double x) => new BuildingMesh(new[]
            {
                new BuildingFeature
                {
                    Kind = "apartments", ZBase = 10, Height = 16,
                    Points = new[] { new[] { x, 0.0 }, new[] { x + 30, 0 }, new[] { x + 30, 8 }, new[] { x + 8, 8 },
                        new[] { x + 8, 30 }, new[] { x, 30 } },
                },
            }, new Dictionary<BuildingFeature, Shelter>(), Repo.Contract.BigLodge, BuildingRegion.Vail).Plans.Single();
            var plan = Enumerable.Range(0, 100).Select(i => House(i)).First(p => p.Dress.Upper == upper);
            var m = BuildingMesh.Near(new[] { plan }, (plan.Points[0][0], plan.Points[0][1], plan.Ground));
            var joinery = Enumerable.Range(0, m.Tri.Count / 3).Select(t => 3 * t)
                .Where(t => BuiltTests.Made(m, m.Tri[t]) == Surface.Enamel).ToList();
            // a lintel's top and a sill's: four triangles a window, of five storeys the lowest without shutters
            double windows = joinery.Count(t => m.Nrm[m.Tri[t]].Y > 0.9f) / 4.0;
            Assert.That(windows, Is.GreaterThan(50));
            Assert.That(joinery.Count, Is.EqualTo(windows / 5 * 24 + windows * 4 / 5 * each).Within(1e-6));
        }

        [Test]
        public void TheShaderDrawsAWindowWhereTheWoodworkFramesIt()
        {
            string hlsl = File.ReadAllText(Path.Combine(Repo.Root, "unity/Assets/Game/World/Shaders/Facade.hlsl"));
            string surface = File.ReadAllText(Path.Combine(Repo.Root, "unity/Assets/Game/World/Shaders/Surface.hlsl"));
            double Number(string text, string name) => double.Parse(Regex.Match(text, $@"\b{name} = (-?[\d.]+)").Groups[1].Value,
                System.Globalization.CultureInfo.InvariantCulture);
            string Block(string opens) => Regex.Match(hlsl, Regex.Escape(opens) + @"\)?\s*\{(?<b>[^}]*)").Groups["b"].Value;
            string plain = Regex.Match(hlsl, "float halfWide = .*;").Value;
            var blocks = new Dictionary<FacadeKind, string>
            {
                [FacadeKind.Casement] = plain, [FacadeKind.Shuttered] = plain, [FacadeKind.Shop] = Block("kind > 1.5 && kind < 2.5"),
                [FacadeKind.DoubleHung] = Block("kind > 2.5 && kind < 3.5"), [FacadeKind.Cabin] = Block("kind > 3.5 && kind < 4.5"),
                [FacadeKind.WindowWall] = Block("else if (kind > 6.5"),
            };
            foreach (var (kind, text) in blocks)
            {
                var (half, foot, head, around) = new Facade(kind, 3.2, 20, 3).Opening(0, 1);
                double Of(string name) => Regex.IsMatch(text, $@"\b{name} = ") ? Number(text, name) : Number(plain, name);
                Assert.That(foot, Is.EqualTo(Of("lo")), $"{kind}'s foot");
                Assert.That(head, Is.EqualTo(Of("hi")), $"{kind}'s head");
                Assert.That(around, Is.EqualTo(Of("around")), $"{kind}'s surround");
                if (kind != FacadeKind.Shop && kind != FacadeKind.WindowWall)
                    Assert.That(half, Is.EqualTo(Of("halfWide")), $"{kind}'s half width");
            }
            Assert.That(blocks[FacadeKind.Shop], Does.Contain("min(0.95, 0.5 * bay - 0.4)"));
            Assert.That(blocks[FacadeKind.WindowWall], Does.Contain("0.5 * bay - 0.6"));
            Assert.That(hlsl, Does.Contain("hi = min(hi, high - 0.42)"));
            Assert.That(Number(surface.Replace("[", " = "), "_SA_FacadePaint"), Is.GreaterThanOrEqualTo(3 * Facade.Paints.Length));
            foreach (var (name, s) in new[] { ("SA_TIMBER", Surface.Timber), ("SA_STONE", Surface.Stone) })
                Assert.That(surface, Does.Contain($"#define {name} {(int)s}\n").Or.Contain($"#define {name} {(int)s}\r\n"));
        }
    }
}
