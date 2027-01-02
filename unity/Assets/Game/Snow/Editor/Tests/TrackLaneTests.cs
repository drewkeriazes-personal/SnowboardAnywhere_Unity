using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTests
{
    /// <summary>
    /// A lane's index buffer: the ribbon (submesh 0) and the stamp pass's blocks (the rest) hold the same triangles in
    /// ranges of their own, through every way a lane changes them.
    /// </summary>
    public sealed class TrackLaneTests
    {
        static readonly int P = TrackProfile.P, QuadIndices = (TrackProfile.P - 1) * 6;

        Material _material;
        TrackLane _lane;
        readonly List<string> _warnings = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _warnings.Clear();
            Application.logMessageReceived += Hear;
            _material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            _lane = new TrackLane("test lane", _material, _material, (x, z) => 0, null);
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= Hear;
            _lane.Dispose();
            Object.DestroyImmediate(_material);
        }

        void Hear(string message, string stack, LogType type)
        {
            if (message.Contains("SetSubMesh")) _warnings.Add(message);
        }

        [Test]
        public void NoSubmeshSharesIndicesWithAnother()
        {
            var ranges = Enumerable.Range(0, _lane.mesh.subMeshCount).Select(s => _lane.mesh.GetSubMesh(s))
                .OrderBy(r => r.indexStart).ToList();
            Assert.That(ranges.Count, Is.GreaterThan(1));
            for (int i = 1; i < ranges.Count; i++)
                Assert.That(ranges[i].indexStart, Is.EqualTo(ranges[i - 1].indexStart + ranges[i - 1].indexCount), $"range {i}");
            Assert.That(_warnings, Is.Empty);
        }

        /// <summary>strokes over block borders, a gap, and the join of the ring's last slot to its first</summary>
        [Test]
        public void TheStampBlocksHoldTheRibbonsTriangles()
        {
            Lay(300);
            _lane.Gap();
            Lay(TrackRing.Max - 300 + 1);
            _lane.Flush();

            var ribbon = AssertCopiesMatch();
            AssertJoin(ribbon, 249, 250);
            AssertBroken(ribbon, 300);
            AssertJoin(ribbon, TrackRing.Max - 2, TrackRing.Max - 1);
            AssertJoin(ribbon, TrackRing.Max - 1, 0);
            AssertBroken(ribbon, 1);
        }

        /// <summary>slot 0 joins the ring's last slot across the wrap, until that slot is laid again</summary>
        [Test]
        public void OverwritingTheLastSlotBreaksTheJoinAcrossTheWrap()
        {
            Lay(TrackRing.Max + 1);
            _lane.Flush();
            AssertJoin(AssertCopiesMatch(), TrackRing.Max - 1, 0);

            Lay(TrackRing.Max - 1);
            _lane.Flush();
            AssertBroken(AssertCopiesMatch(), 0);
        }

        /// <summary>two writers share the lane: one's overwritten section leaves the section that joined it with no quads</summary>
        [Test]
        public void AnOverwrittenJoinBreaksInBothCopies()
        {
            long first = _lane.Add(Section(0), -1);
            _lane.Add(Section(1), -1);
            _lane.Add(Section(2), first);
            _lane.Flush();
            AssertJoin(AssertCopiesMatch(), 0, 2);

            _lane.Gap();
            Lay(TrackRing.Max - 3);
            _lane.Flush();
            _lane.Add(Section(0), -1); // slot 0 again
            _lane.Flush();
            AssertBroken(AssertCopiesMatch(), 2);
        }

        /// <summary>
        /// laying a section may upload part of the lane at once, and a frame can be drawn before the next Flush: no quad of it may
        /// run from the new section to one far off that had joined the section it replaced
        /// </summary>
        [Test]
        public void NothingUploadedEarlyJoinsANewSectionToAnOldOne()
        {
            // snow 4 cm over every run between two sections, so that each join carries it
            _lane.Dispose();
            _lane = new TrackLane("test lane", _material, _material, (x, z) => 0.04f * Mathf.Abs(Mathf.Sin(Mathf.PI * 2 * z)), null);
            long a = -1, b = -1;
            for (int k = 0; k < TrackRing.Max + 20; k++)
            {
                if (k % 2 == 0) a = _lane.Add(OnSnow(k / 2), a);
                else b = _lane.Add(OnSnow(1000 + k / 2), b); // the other writer, half a kilometre on
                if (k < TrackRing.Max - 2) continue;
                AssertShort(_lane.mesh, k);
            }

            static TrackSection OnSnow(int k)
            {
                var s = Section(k);
                s.Z = WorldFrame.Origin.z;
                return s;
            }
        }

        /// <summary>no triangle of the mesh as uploaded is longer than two sections</summary>
        static void AssertShort(Mesh mesh, int laid)
        {
            var at = mesh.vertices;
            var ribbon = mesh.GetIndices(0);
            float longest = 0;
            for (int i = 0; i < ribbon.Length; i += 3)
                longest = Mathf.Max(longest, Mathf.Abs(at[ribbon[i]].z - at[ribbon[i + 2]].z));
            Assert.That(longest, Is.LessThan(1.1f), $"m, after section {laid}");
        }

        [Test]
        public void ClearEmptiesBothCopies()
        {
            Lay(600);
            _lane.Flush();
            _lane.Clear();
            _lane.Flush();
            Assert.That(AssertCopiesMatch(), Is.All.Zero);
        }

        /// <summary>a replay shows the lane as far as he had cut it, both ways and over the ring's end, and then all of it again</summary>
        [TestCase(600, 200, 350)]
        [TestCase(TrackRing.Max + 100, TrackRing.Max - 50, TrackRing.Max + 40)]
        public void AReplayDrawsOnlyWhatHeHadCut(int laid, int early, int late)
        {
            LayTimed(1, laid);
            _lane.Flush();
            var whole = AssertCopiesMatch();
            foreach (int at in new[] { early, late, early })
            {
                _lane.ShowAt(at);
                var shown = AssertCopiesMatch();
                for (int n = laid; n > laid - 200 && n > 1; n--) // section n is slot n - 1
                {
                    int slot = (n - 1) % TrackRing.Max;
                    Assert.That(Quads(shown, slot), Is.EqualTo(n <= at ? Quads(whole, slot) : new int[QuadIndices]), $"section {n} at {at}");
                }
            }
            _lane.ShowAt(double.PositiveInfinity);
            Assert.That(AssertCopiesMatch(), Is.EqualTo(whole));
        }

        [Test]
        public void ARewindTakesTheTrackAfterItAway([Values] bool shownFirst)
        {
            LayTimed(1, 20);
            if (shownFirst) _lane.ShowAt(8);
            _lane.Undo(12);
            LayTimed(13, 14);
            _lane.Flush();
            var ribbon = AssertCopiesMatch();
            AssertJoin(ribbon, 10, 11);
            for (int slot = 12; slot <= 20; slot++) AssertBroken(ribbon, slot);
            AssertJoin(ribbon, 20, 21);
        }

        /// <summary>the snow stands 4 cm over the ribbon between z 1 and 1.5: both its sections carry that, however they age</summary>
        [TestCase(false, false, 0.04f)]
        [TestCase(true, false, 0)]
        [TestCase(false, true, 0)]
        public void ASectionCarriesHowFarTheSnowStandsOverItsRuns(bool gap, bool pipe, float over)
        {
            float Snow(float x, float z) => 0.04f * Mathf.Max(0, 1 - Mathf.Abs(z - 1.25f) / 0.25f);
            _lane.Dispose();
            _lane = new TrackLane("test lane", _material, _material, Snow, null);
            for (int k = 0; k < 5; k++)
            {
                if (gap && k == 3) _lane.Gap();
                var s = Section(k);
                (s.Z, s.Groomed, s.Canopy, s.InPipe) = (WorldFrame.Origin.z, 0.5f, 0.25f, pipe);
                _lane.Add(s);
            }
            for (int i = 0; i < 60; i++) _lane.Tick(0.1f);
            var ground = new List<Vector4>();
            _lane.mesh.GetUVs(4, ground);
            for (int s = 0; s < 5; s++)
                for (int k = 0; k < P; k++)
                {
                    var g = ground[s * P + k];
                    Assert.That(g.x, Is.EqualTo(s == 2 || s == 3 ? over : 0).Within(1e-4), $"section {s}");
                    Assert.That((g.y, g.z), Is.EqualTo((pipe ? -1f : 0.5f, 0.25f)), $"section {s}'s cover");
                }
        }

        /// <summary>a section a second</summary>
        void LayTimed(int from, int to)
        {
            for (int n = from; n <= to; n++) { _lane.Now = n; _lane.Add(Section(n)); }
        }

        static int[] Quads(int[] ribbon, int slot) => ribbon.Skip(slot * QuadIndices).Take(QuadIndices).ToArray();

        void Lay(int sections)
        {
            for (int k = 0; k < sections; k++) _lane.Add(Section(k));
        }

        static TrackSection Section(int k)
        {
            var o = WorldFrame.Origin;
            return new TrackSection
            {
                X = o.x, Y = o.y + k * 0.5, AcrossX = 1, HalfWidth = 0.15f, Depth = 0.05f, Fill = 1, NormalZ = 1,
            };
        }

        /// <summary>the blocks' indices, end to end, are the ribbon's; returns them</summary>
        int[] AssertCopiesMatch()
        {
            var mesh = _lane.mesh;
            var ribbon = mesh.GetIndices(0);
            var blocks = Enumerable.Range(1, mesh.subMeshCount - 1).SelectMany(s => mesh.GetIndices(s)).ToArray();
            Assert.That(ribbon.Length, Is.EqualTo(TrackRing.Max * QuadIndices));
            Assert.That(blocks.SequenceEqual(ribbon), Is.True, "the stamp's blocks differ from the ribbon");
            return ribbon;
        }

        /// <summary>slot `to`'s quads run from slot `from`'s vertices to its own</summary>
        static void AssertJoin(int[] ribbon, int from, int to)
        {
            var corners = ribbon.Skip(to * QuadIndices).Take(QuadIndices).Distinct();
            Assert.That(corners, Is.EquivalentTo(Enumerable.Range(from * P, P).Concat(Enumerable.Range(to * P, P))),
                $"slot {to} joins slot {from}");
        }

        static void AssertBroken(int[] ribbon, int slot) =>
            Assert.That(ribbon.Skip(slot * QuadIndices).Take(QuadIndices), Is.All.Zero, $"slot {slot} joins nothing");
    }
}
