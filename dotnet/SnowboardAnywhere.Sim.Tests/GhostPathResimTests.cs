using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// A run over a Challenge ghost's path kept and ridden again: each ability, a fall on it, on and off it, a clock that ran
    /// while he stood; and the recording's text, with the older version and damaged ones.
    /// </summary>
    public class GhostPathResimTests
    {
        static readonly GhostAbility[] Abilities = { GhostAbility.Melt, GhostAbility.Freeze, GhostAbility.Boost };
        static readonly PlaneGround Hill = new PlaneGround(15);

        static TapedRide OnTheHill(Collider collider = null)
        {
            var r = new Rider(Hill, collider);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = 9; r.Vz = -Math.Tan(15 * D) * 9;
            return new TapedRide(r);
        }

        static Rider Other(Collider collider = null)
        {
            var r = new Rider(Hill, collider);
            r.Reset(3, 5, 2, 77);
            return r;
        }

        /// <summary>the path under him from now on, <paramref name="steps"/> old and a step older after each of the ride's</summary>
        static GhostPatch Lay(TapedRide ride, GhostAbility ability, int steps = 0)
        {
            var path = new GhostPatch(ability, GhostRuns.Winding(20, 90)) { Steps = steps };
            ride.R.SnowPatch = path;
            ride.Clock.Stepped += () => path.Steps++;
            return path;
        }

        static void IsTheSame(ResimResult again)
        {
            TestContext.WriteLine(again);
            Assert.That(again.Compared, Is.GreaterThan(20), "samples to compare with");
            Assert.That(again.Same, again.ToString());
            Assert.That(again.Unheld, Is.False);
            Assert.That(again.OtherTuning, Is.False);
        }

        [TestCaseSource(nameof(Abilities))]
        public void ARunOverAPathRidesAgain(GhostAbility ability)
        {
            var bare = OnTheHill().Ride(70, GhostRuns.Hands);
            var ride = OnTheHill();
            Lay(ride, ability);
            ride.Ride(70, GhostRuns.Hands);
            Assert.That(Geom2D.Length(ride.R.X - bare.R.X, ride.R.Y - bare.R.Y), Is.GreaterThan(0.5), "the path changed his ride");
            Assert.That(ride.Log.Parts.Select(p => p.Continues), Is.EqualTo(new[] { false, true }), "in one go, over the minute");
            Assert.That(ride.Log.Parts[1].Path.Value.Step, Is.EqualTo(RunLog.PartSteps));
            for (int run = 0; run < 2; run++) IsTheSame(ride.Again(Other()));
            // from the middle: the path is laid at once, not grown from the start
            var late = RunRecording.Read(ride.Log.Cut(65, 69).ToText());
            Assert.That(late.Parts.Count, Is.EqualTo(1));
            IsTheSame(Resim.Run(late, Other(), ride.Path.samples.Where(s => s.t > 60 && s.t <= 69).ToList()));
        }

        [TestCaseSource(nameof(Abilities))]
        public void AFallOnAPathFallsAgain(GhostAbility ability)
        {
            var wall = new Collider();
            wall.addWall(-60, 70, 60, 70, -80, 20);
            var ride = OnTheHill(wall);
            Lay(ride, ability);
            ride.Ride(12, GhostRuns.Hands);
            Assert.That(ride.Falls, Is.Not.Empty, "into the wall");
            Assert.That(ride.Saved().Parts.SelectMany(p => p.Happened).Count(n => n.Fall), Is.EqualTo(ride.Falls.Count));
            IsTheSame(ride.Again(Other(wall)));
        }

        [Test]
        public void OnAndOffAPathEachPartHasItsOwnSnow()
        {
            var ride = OnTheHill().Ride(3, GhostRuns.Hands);
            Lay(ride, GhostAbility.Freeze, 360); // both ghosts are past him, so he is on their paths
            ride.Ride(3, GhostRuns.Hands);
            Lay(ride, GhostAbility.Boost, 720);
            ride.Ride(3, GhostRuns.Hands);
            ride.R.SnowPatch = null;
            ride.Ride(3, GhostRuns.Hands);
            Assert.That(ride.Saved().Parts.Select(p => p.Path?.Ability), Is.EqualTo(
                new GhostAbility?[] { null, GhostAbility.Freeze, GhostAbility.Boost, null }));
            Assert.That(ride.Saved().Parts[1].Path.Value.Step, Is.EqualTo(360));
            var fresh = Other();
            IsTheSame(ride.Again(fresh));
            Assert.That(fresh.SnowPatch, Is.Null, "his own snow is put back");
        }

        [Test]
        public void APathThatAgedWhileHeStoodStartsAPart()
        {
            var ride = OnTheHill();
            Lay(ride, GhostAbility.Freeze);
            ride.Ride(3, GhostRuns.Hands);
            for (int i = 0; i < 60; i++) ride.Clock.Carry(1.0 / 60); // behind the map
            ride.Ride(5, GhostRuns.Hands);
            var parts = ride.Log.Parts;
            Assert.That(parts.Count, Is.EqualTo(2));
            Assert.That(parts[1].Path.Value.Step, Is.EqualTo(parts[0].Steps.Count + 120).Within(1), "a second older");
            IsTheSame(ride.Again(Other()));
        }

        // ---- the text

        static byte[] Unpacked(string text)
        {
            var o = new MemoryStream();
            using (var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress)) zip.CopyTo(o);
            return o.ToArray();
        }

        static string Packed(byte[] b)
        {
            var o = new MemoryStream();
            using (var zip = new DeflateStream(o, CompressionLevel.Fastest, true)) zip.Write(b, 0, b.Length);
            return Convert.ToBase64String(o.ToArray());
        }

        static byte[] With(byte[] b, int at, int value)
        {
            var c = (byte[])b.Clone();
            BitConverter.GetBytes(value).CopyTo(c, at);
            return c;
        }

        /// <summary>where the header holds the version, the hash of the paths' numbers, the ghosts' count and the first's length</summary>
        const int VersionAt = 4, PathIdAt = 20, GhostsAt = 24, SamplesAt = 28;

        static byte[] OverAPath()
        {
            var ride = OnTheHill();
            Lay(ride, GhostAbility.Melt);
            return Unpacked(ride.Ride(3, GhostRuns.Hands).Log.Cut(0, 3).ToText());
        }

        [Test]
        public void ATextWithAPathReadsBackAsItWas()
        {
            var b = OverAPath();
            Assert.That(BitConverter.ToInt32(b, GhostsAt), Is.EqualTo(1));
            Assert.That(BitConverter.ToInt32(b, SamplesAt), Is.EqualTo(901));
            Assert.That(Unpacked(RunRecording.Read(Packed(b)).ToText()), Is.EqualTo(b));
        }

        /// <summary>as version 2 wrote it: no ghosts in the header, no path on the part, and a path under him only marked</summary>
        [Test]
        public void AVersion2TextRidesAsItDid()
        {
            var ride = OnTheHill();
            ride.R.SnowPatch = new OneSnow(new SnowFeel(0.5, 0.04, 0, 1, 0.4, 0.004));
            ride.Ride(3, GhostRuns.Hands);
            var b = Unpacked(ride.Log.Cut(0, ride.Log.T).ToText());
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(1));
            var old = With(b.Take(PathIdAt).Concat(b.Skip(SamplesAt)).Take(b.Length - 12).ToArray(), VersionAt, 2);
            var run = RunRecording.Read(Packed(old));
            Assert.That(run, Is.Not.Null);
            Assert.That(run.Parts.Single().Unheld);
            Assert.That(run.Parts.Single().Path, Is.Null);
            var again = Other();
            again.SnowPatch = ride.R.SnowPatch;
            var result = Resim.Run(run, again, ride.Path.samples);
            Assert.That(result.Same, "the snow the caller laid is left under him: " + result);
            Assert.That((result.Unheld, result.OtherTuning), Is.EqualTo((true, false)));
            Assert.That(again.SnowPatch, Is.SameAs(ride.R.SnowPatch));
        }

        [Test]
        public void ADamagedTextNeverThrows()
        {
            var b = OverAPath();
            for (int cut = 0; cut < b.Length; cut += 97)
                Assert.That(RunRecording.Read(Packed(b.Take(cut).ToArray())), Is.Null, $"cut at {cut}");
            foreach (int value in new[] { -1, int.MaxValue, int.MinValue, 0x01010101 })
            {
                for (int at = 0; at < 80; at++)
                    Assert.DoesNotThrow(() => RunRecording.Read(Packed(With(b, at, value))), $"{value} at {at}");
                for (int at = b.Length - 12; at <= b.Length - 4; at++)
                    Assert.DoesNotThrow(() => RunRecording.Read(Packed(With(b, at, value))), $"{value} at {at}");
            }
            int ghost = b.Length - 12, ability = b.Length - 8;
            var bad = new[] { (VersionAt, 4), (SamplesAt, 1), (SamplesAt, 0), (ghost, 1), (ghost, -2), (ability, 0), (ability, 4) };
            foreach (var (at, value) in bad)
                Assert.That(RunRecording.Read(Packed(With(b, at, value))), Is.Null, $"{value} at {at}");
            var far = (byte[])b.Clone();
            BitConverter.GetBytes(1e7).CopyTo(far, SamplesAt + 4 + 24 * 5 + 8); // the sixth sample's x
            Assert.That(RunRecording.Read(Packed(far)), Is.Null, "a ghost that jumps");
            foreach (int beside in new[] { 4, 6 }) BitConverter.GetBytes(double.NaN).CopyTo(far, SamplesAt + 4 + 24 * beside + 8);
            Assert.That(RunRecording.Read(Packed(far)), Is.Null, "a ghost that jumps between lost poses");
        }

        [Test]
        public void APathOnOtherNumbersIsAnotherRun()
        {
            var b = OverAPath();
            Assert.That(Resim.Run(RunRecording.Read(Packed(With(b, PathIdAt, 5))), Other()).OtherTuning);
            var bare = Unpacked(OnTheHill().Ride(1).Log.Cut(0, 1).ToText());
            Assert.That(Resim.Run(RunRecording.Read(Packed(With(bare, PathIdAt, 5))), Other()).OtherTuning, Is.False, "no path in it");
        }
    }
}
