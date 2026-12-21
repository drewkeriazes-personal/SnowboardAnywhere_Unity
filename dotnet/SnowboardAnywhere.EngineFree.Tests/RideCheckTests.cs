using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Port of the TS streaming and determinism check (game/tools/ridecheck.mjs): a straight tuck run from the resort start,
    /// ridden again and again through the production ride (RideSession on a streaming PackStream) with a restart between,
    /// is the same ride frame for frame. Three runs in one session: a cold one on an empty pack, then runs 1 and 2 on the
    /// tiles it loaded. Run 2 = run 1 is TS's check (both start on loaded tiles). Cold = run 1 says a fresh session's first
    /// ride is a restart's ride; it does not race the stream, since RideSession.Surround loads the 3 x 3 fine and mask tiles
    /// under the rider synchronously each step, so only a tile beyond that block arriving could split them. A rider field a
    /// restart leaves behind shows as the first frame that differs.
    /// Synth runs in CI; Vail is ignored without packs/vail, so it runs on the PC.
    /// </summary>
    public sealed class RideCheckTests
    {
        /// <summary>ridecheck.mjs's default run length (s)</summary>
        const double Seconds = 25;
        const double Frame = 1.0 / 60;
        const double MphPerMs = 2.23694;

        /// <summary>ridecheck's fields, in its order</summary>
        static readonly string[] Names =
            "x y z vx vy vz heading speed steps coarse crashed rock scree groomed canopy onGround edge skid latG jump".Split(' ');

        static double[] State(Rider r) => new[]
        {
            r.X, r.Y, r.Z, r.Vx, r.Vy, r.Vz, r.Heading, r.Speed, r.Steps, r.CoarseSteps, r.Crashed,
            r.Surface.Rock, r.Surface.Scree, r.Surface.Groomed, r.Surface.Canopy, r.OnGround ? 1 : 0, r.EdgeAngle, r.Skid, r.LateralG,
            r.JumpCharge,
        };

        [TestCase("synth")]
        [TestCase("vail")]
        public void TheSameTuckRunTwiceIsTheSameRide(string slug)
        {
            var log = new ConcurrentQueue<string>();
            var session = new RideSession(new PackStream(PackReader.Load(Repo.PackDir(slug)), log.Enqueue));
            var cold = Ride(session, "cold run");
            var run1 = Ride(session, "run 1");
            var run2 = Ride(session, "run 2");

            Assert.Multiple(() =>
            {
                AssertSame(run1, run2, "run 2 against run 1");
                AssertSame(cold, run1, "run 1 (loaded tiles) against the cold run (empty pack)");
                Assert.That(log, Is.Empty, "no tile failed to load");
            });
        }

        /// <summary>
        /// the rider placed at the resort start, as the game's restart places it (RideModes.Restart lands in
        /// RideSession.Place), then the tuck held for <see cref="Seconds"/>; the state after every frame
        /// </summary>
        static List<double[]> Ride(RideSession session, string label)
        {
            var meta = session.Pack.Meta;
            var r = session.Rider;
            session.Place(meta.StartX, meta.StartY, meta.StartHeading, false); // not groomed, as UserProfile.Start
            Assert.That((r.X, r.Y, r.Steps), Is.EqualTo((meta.StartX, meta.StartY, 0)), $"{label}: the restart is at the start");

            var track = new List<double[]>();
            var tuck = new Input { Tuck = true };
            double top = 0;
            for (int i = 0; i < (int)Math.Round(Seconds / Frame); i++)
            {
                session.Tick(Frame, tuck);
                track.Add(State(r));
                top = Math.Max(top, r.Speed);
            }
            TestContext.WriteLine($"{label}: top {top * MphPerMs:F0} mph, end {r.X:F1}, {r.Y:F1}, steps {r.Steps}, "
                + $"coarse steps {r.CoarseSteps}, "
                + $"tiles loaded: {Tiles(session.Pack)}");
            // RideSession.Surround reads the tiles under the rider at once, so no step falls back to a coarser set
            Assert.That(r.CoarseSteps, Is.Zero, $"{label}: every step read the 1 m heights");
            return track;
        }

        static void AssertSame(List<double[]> want, List<double[]> got, string what)
        {
            int diff = Enumerable.Range(0, want.Count).FirstOrDefault(i => !want[i].SequenceEqual(got[i]), -1);
            Assert.That(diff, Is.EqualTo(-1), diff < 0 ? what
                : $"{what}: differs from frame {diff} ({diff * Frame:F2} s): {Differences(want[diff], got[diff])}");
        }

        static string Differences(double[] a, double[] b) =>
            string.Join(" ", Names.Select((n, k) => a[k] == b[k] ? null : $"{n}={a[k]:R}|{b[k]:R}").Where(s => s != null));

        /// <summary>the fine tiles and each streamed mask set's tiles in memory</summary>
        static string Tiles(PackReader pack)
        {
            var parts = new List<string>();
            if (pack.Fine != null) parts.Add($"fine {pack.Fine.LoadedCount}");
            foreach (var (name, k) in new[] { ("mask", pack.Mask), ("moguls", pack.Moguls) })
                if (k != null) parts.Add($"{name} {Loaded(k)}");
            return string.Join(", ", parts);
        }

        static int Loaded(MaskSet k)
        {
            var g = k.Meta;
            int n = 0;
            for (int j = 0; j < g.TilesY; j++)
                for (int i = 0; i < g.TilesX; i++)
                    if (k.Has(g.MinX + (i + 0.5) * k.Size, g.MinY + (j + 0.5) * k.Size)) n++;
            return n;
        }
    }
}
