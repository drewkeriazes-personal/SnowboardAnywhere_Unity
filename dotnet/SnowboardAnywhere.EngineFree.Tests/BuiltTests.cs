using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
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
        internal static Features Pack(string slug)
        {
            string f = Path.Combine(Repo.PackDir(slug), "features.json");
            if (!File.Exists(f)) Assert.Ignore($"no {f} (set SBA_PACKS)");
            return Features.Parse(File.ReadAllText(f));
        }

        internal static Surface Made(BuiltMesh m, int vertex) => (Surface)((int)Math.Round(m.Col[vertex].a * 255) / 2);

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
