using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the pieces built in the shared real materials: sound meshes, and exactly the shapes the ride already knows</summary>
    public sealed class BuiltTests
    {
        sealed class Recorder : IBuildingColliders
        {
            public readonly List<string> Calls = new List<string>();
            public void Post(double x, double y, double r, double b, double t) =>
                Calls.Add(FormattableString.Invariant($"post {x} {y} {r} {b} {t}"));
            public void Footprint(double[][] pts, double b, double t) =>
                Calls.Add(FormattableString.Invariant($"foot {b} {t} ") + string.Join(" ", pts.Select(p =>
                    FormattableString.Invariant($"{p[0]},{p[1]}"))));
        }

        internal static Features Vail()
        {
            string f = Path.Combine(Repo.PackDir("vail"), "features.json");
            if (!File.Exists(f)) Assert.Ignore($"no {f} (set SBA_PACKS)");
            return Features.Parse(File.ReadAllText(f));
        }

        static (List<string> calls, List<((int x, int y) k, MeshBuf m)> cells, List<DressedBuilding> dressed) Built(Features f,
            bool heroes)
        {
            var colliders = new Recorder();
            var dressed = heroes ? new List<DressedBuilding>() : null;
            var cells = BuildingMesh.Cells(f, Shelters.Find(f.Buildings, Shelters.Stations(f.Lifts)), colliders, Repo.Contract.BigLodge,
                dressed);
            return (colliders.Calls, cells, dressed);
        }

        static Surface Made(BuiltMesh m, int vertex) => (Surface)((int)Math.Round(m.Col[vertex].a * 255) / 2);

        /// <summary>every number finite, every normal a unit, every coat a known surface, and every triangle facing the way its normals
        /// do</summary>
        internal static void Sound(BuiltMesh m, string what)
        {
            Assert.That(m.Tri, Is.Not.Empty, what);
            Assert.That(new[] { m.Nrm.Count, m.Uv.Count, m.Col.Count }, Is.All.EqualTo(m.Pos.Count), what);
            // plain ifs: a message built per vertex takes a minute over the village
            for (int i = 0; i < m.Pos.Count; i++)
            {
                if (!float.IsFinite(m.Pos[i].Magnitude + m.Uv[i].u + m.Uv[i].v)) Assert.Fail($"{what}: vertex {i} is not finite");
                if (!(Math.Abs(m.Nrm[i].Magnitude - 1) < 1e-3)) Assert.Fail($"{what}: normal {i} is {m.Nrm[i].Magnitude} long");
                if (Made(m, i) >= (Surface)BuiltSurfaces.Count) Assert.Fail($"{what}: vertex {i} is of no surface");
            }
            for (int t = 0; t < m.Tri.Count; t += 3)
            {
                Float3 a = m.Pos[m.Tri[t]], b = m.Pos[m.Tri[t + 1]], c = m.Pos[m.Tri[t + 2]], n = m.Nrm[m.Tri[t]] + m.Nrm[m.Tri[t + 1]]
                    + m.Nrm[m.Tri[t + 2]];
                var front = BuiltMesh.Cross(b - a, c - a);
                if (front.Magnitude < 1e-7f) continue; // a sliver at a pole
                if (BuiltMesh.Dot(front.Normalized, n) < -0.05f) Assert.Fail($"{what}: triangle {t / 3} faces away from its normals");
            }
        }

        [Test]
        public void TheHeroBuildingIsAsSolidAsThePlainOneAndLeavesItsCell()
        {
            var f = Vail();
            var plain = Built(f, false);
            var hero = Built(f, true);
            Assert.That(hero.calls, Is.EqualTo(plain.calls), "the colliders");
            Assert.That(hero.dressed.Count, Is.EqualTo(1));
            Assert.That(hero.cells.Sum(c => c.m.Count), Is.LessThan(plain.cells.Sum(c => c.m.Count)),
                "the plain one is still in its cell");
            Sound(hero.dressed[0].Levels[0], "the hero building");
        }

        [Test]
        public void TheHeroBuildingKeepsItsWallsEavesAndRidge()
        {
            var f = Vail();
            var b = f.Buildings.First(x => x.Name == BuildingMesh.Hero);
            var plain = new MeshBuf();
            new BuildingMesh(f.Buildings, new Dictionary<BuildingFeature, Shelter>(), null, Repo.Contract.BigLodge).Extrude(b, plain);
            var dressed = Built(f, true).dressed[0];
            double ridge = Enumerable.Range(0, plain.Count).Max(i => plain.pos[3 * i + 2]);
            // chimneys stand over the ridge and the snow lies on it, so look at the shakes
            double shakes = dressed.Levels[0].Pos.Where((p, i) => Made(dressed.Levels[0], i) == Surface.Shingle).Max(p =>
                p.Y) + dressed.Origin.z;
            Assert.That(shakes, Is.EqualTo(ridge).Within(0.15));
            // nothing a skier could meet at head height stands more than a balcony's depth off the walls
            foreach (var p in dressed.Levels[0].Pos.Where(p => p.Y < 2))
                Assert.That(Off(b.Points, p.X + dressed.Origin.x, p.Z + dressed.Origin.y), Is.LessThan(0.25), $"{p.X}, {p.Y}, {p.Z}");
        }

        /// <summary>how far (x, y) is from the footprint's edge</summary>
        static double Off(double[][] pts, double x, double y)
        {
            double best = double.PositiveInfinity;
            for (int i = 0; i < pts.Length; i++)
            {
                double[] a = pts[i], b = pts[(i + 1) % pts.Length];
                double ex = b[0] - a[0], ey = b[1] - a[1], l2 = ex * ex + ey * ey;
                double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((x - a[0]) * ex + (y - a[1]) * ey) / l2));
                best = Math.Min(best, Geom2D.Length(x - a[0] - t * ex, y - a[1] - t * ey));
            }
            return best;
        }

        [Test]
        public void APackWithoutTheHeroDressesNothing()
        {
            var f = Vail();
            f.Buildings.RemoveAll(b => b.Name == BuildingMesh.Hero);
            Assert.That(Built(f, true).dressed, Is.Empty);
        }

        /// <summary>the kit has to take any village footprint before it spreads: slivers, short walls, one storey, six</summary>
        [Test]
        public void EveryNamedVailBuildingCanBeBuiltInTheKit()
        {
            int n = 0;
            foreach (var b in Vail().Buildings.Where(b => !string.IsNullOrEmpty(b.Name) && b.Points.Length > 3))
            {
                var pts = b.Points.Take(b.Points.Length - (b.Points[0].SequenceEqual(b.Points[^1]) ? 1 : 0)).ToList();
                double area = Shelters.SignedArea2(pts) / 2;
                if (area < 0) pts.Reverse();
                double hi = b.ZMax ?? b.ZBase;
                Sound(VillageKit.Build(pts, Math.Abs(area), b.ZBase - 2.5, hi, hi + Math.Max(3, b.Height), 0.85, out _), b.Name);
                n++;
            }
            Assert.That(n, Is.GreaterThan(20));
        }

        [TestCase(3)]
        [TestCase(6.5)]
        [TestCase(11)]
        [TestCase(30)]
        public void ATowerReachesItsRopeAndStandsOnItsGround(double height)
        {
            var m = LiftKit.Tower(height);
            Sound(m, $"a {height} m tower");
            Assert.That(m.Pos.Min(p => p.Y), Is.LessThan(0));
            // the wheels' tops are at the rope, 0.2 m wheels a radius under it
            var tyres = m.Pos.Where((p, i) => Made(m, i) == Surface.Rubber && p.Y > height - 1.2).ToList();
            Assert.That(tyres.Max(p => p.Y), Is.EqualTo(height).Within(0.06));
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(6)]
        public void AChairIsAsWideAndAsLowAsTheOneTheRiderSitsIn(int seats)
        {
            var m = LiftKit.Chair(seats);
            Sound(m, $"a {seats} seat chair");
            Assert.That(m.Pos.Max(p => p.X) - m.Pos.Min(p => p.X), Is.EqualTo(LiftRuntime.ChairWidth(seats)).Within(0.1));
            var seat = m.Pos.Where((p, i) => Made(m, i) == Surface.Rubber && p.Y < LiftRuntime.CHAIR_SEAT_TOP + 0.03);
            Assert.That(seat.Max(p => p.Y), Is.EqualTo(LiftRuntime.CHAIR_SEAT_TOP).Within(0.005));
        }

        [TestCase(JibProfile.Rainbow)]
        [TestCase(JibProfile.Flat)]
        [TestCase(JibProfile.Down)]
        [TestCase(JibProfile.DownFlatDown)]
        public void TheRailsTopIsTheLineTheBoardGrinds(JibProfile kind)
        {
            var j = JibShape.Build(JibType.Rail, kind, 11, 40, -25, 0.7, 14, 100, 0, RailTop.FlatBar);
            double z0 = j.TopAt(0, out _);
            var m = RailKit.FlatBar(j, (j.X, j.Y, z0));
            Sound(m, $"a {kind} rail");
            double half = j.HalfTop - 0.006, sin = Math.Sin(j.Heading), cos = Math.Cos(j.Heading);
            var top = new SortedSet<double>();
            for (int i = 0; i < m.Pos.Count; i++)
            {
                var p = m.Pos[i];
                double s = p.X * sin + p.Z * cos, t = p.X * cos - p.Z * sin;
                if (s < -1e-4 || s > j.PlanLength + 0.02) continue; // the nose, bent down into its ramp
                double over = p.Y + z0 - j.TopAt(Math.Max(0, Math.Min(j.PlanLength, s)), out _);
                if (over > 0.001) Assert.Fail($"something stands {over:F4} m over the rail at {s:F2}, {t:F2}");
                if (Math.Abs(over) < 0.001 && Math.Abs(Math.Abs(t) - half) < 0.001) top.Add(Math.Round(s, 2));
            }
            Assert.That(top.Min, Is.EqualTo(0).Within(0.01));
            Assert.That(top.Max, Is.EqualTo(j.PlanLength).Within(0.01));
            Assert.That(top.Zip(top.Skip(1), (a, b) => b - a).Max(), Is.LessThan(0.26), "a gap in the top");
        }

        /// <summary>the shader's own numbers for glass and snow, and its table's room, follow the enum</summary>
        [Test]
        public void TheShaderCountsTheSurfacesAsTheEnumDoes()
        {
            string hlsl = File.ReadAllText(Path.Combine(Repo.Root, "unity/Assets/Game/World/Shaders/Surface.hlsl"));
            int Number(string pattern) => int.Parse(Regex.Match(hlsl, pattern).Groups[1].Value);
            Assert.That(Number(@"#define SA_GLASS (\d+)"), Is.EqualTo((int)Surface.Glass));
            Assert.That(Number(@"#define SA_SNOW (\d+)"), Is.EqualTo((int)Surface.Snow));
            Assert.That(Number(@"_SA_BuiltLook\[(\d+)\]"), Is.GreaterThanOrEqualTo(BuiltSurfaces.Count));
            Assert.That(BuiltSurfaces.Count, Is.EqualTo(Enum.GetValues(typeof(Surface)).Length));
            Assert.That(BuiltSurfaces.Textures.Length, Is.EqualTo((int)Surface.Glass), "the sets come first, glass and snow after them");
            string maps = Path.Combine(Repo.Root, "unity/Assets/Game/World/Built/Resources/Built");
            foreach (string t in BuiltSurfaces.Textures)
                Assert.That(Directory.GetFiles(maps, t + "_*.meta").Length, Is.EqualTo(2), t);
        }
    }
}
