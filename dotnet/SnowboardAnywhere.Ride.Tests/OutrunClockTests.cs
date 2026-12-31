using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>
    /// The lift, the rider and the chase through the shipped mode flow and clock at 30, 60, 120, 144 and 240 fps: the same
    /// place after the same number of steps, to the bit. The keys go in on the frame that starts at a step every rate has.
    /// </summary>
    public class OutrunClockTests
    {
        static readonly int[] Fps = { 30, 60, 144, 240 };
        /// <summary>the steps in a 30 fps frame: every rate has a frame starting on their multiples</summary>
        const int Common = 4;

        sealed class Run
        {
            public readonly List<string> Steps = new List<string>();
            public readonly List<string> Seen = new List<string>();
            public FakeHost Host;
            public RideModes Modes;
            public string Card;

            public void See(string what) { if (!Seen.Contains(what)) Seen.Add(what); }
        }

        /// <summary>
        /// an Outrun ridden at `fps` until a second after the catch; <paramref name="keys"/> before each frame, true to
        /// press the lift key on it
        /// </summary>
        static Run Ride(int fps, LiftLine lift, Func<Run, Input, bool> keys)
        {
            var run = new Run { Host = new FakeHost { Steps = true, StartAt = new StartPoint() } };
            var host = run.Host;
            var ride = host.FakeRide = new FakeRide(host.Log);
            if (lift != null)
            {
                host.Lifts = new OneLift(lift);
                ride.Lift = new LiftRide(Flat.Ground, null, host.Lifts);
            }
            var modes = run.Modes = new RideModes(host);
            modes.Pick(Mode.outrun);
            modes.Place();
            int caught = -1;
            ride.Stepped += () => // after the chase's own handler
            {
                var o = modes.Outrun;
                var r = ride.Rider;
                var at = new List<double> { r.X, r.Y, r.Z, r.Heading, r.Vx, r.Vy, r.Boost ? 1 : 0, ride.Lift?.up ?? 0 };
                at.AddRange(new[] { o.t, o.time, o.score, o.adrenaline, o.boostT });
                foreach (var m in o.monsters) at.AddRange(new[] { m.x, m.y, m.z, m.heading, m.speed, m.phase, m.along, m.liftUp });
                string modesNow = string.Join(",", o.monsters.Select(m => m.mode));
                run.Steps.Add($"{o.phase} {ride.OnLift} {modesNow} {string.Join(" ", at.Select(v => v.ToString("R")))}");
                if (o.phase == OutrunPhase.caught && caught < 0) caught = run.Steps.Count;
                if (ride.OnLift) run.See("rider on the lift");
                if (o.monsters.Any(m => m.mode == MonsterMode.lift)) run.See("monster on the lift");
                if (r.Boost) run.See("boost");
                if (o.phase == OutrunPhase.caught) run.See("caught");
            };
            var input = new Input();
            for (int frame = 0; frame < fps * 200 && (caught < 0 || run.Steps.Count < caught + 120); frame++)
            {
                bool e = run.Steps.Count % Common == 0 && keys(run, input);
                modes.Step(1.0 / fps, input, e);
                if (host.OutrunView.Eating) host.OutrunView.Eaten = true; // the eat over at once: its card is due
            }
            run.Card = modes.OutrunCard;
            return run;
        }

        static void AssertSame(Run want, Run got, int fps)
        {
            int n = Math.Min(want.Steps.Count, got.Steps.Count);
            Assert.That(Math.Abs(want.Steps.Count - got.Steps.Count), Is.LessThan(Common), $"{fps} fps: as many steps to the end");
            for (int i = 0; i < n; i++) Assert.That(got.Steps[i], Is.EqualTo(want.Steps[i]), $"{fps} fps: step {i + 1}");
            Assert.That(got.Seen, Is.EqualTo(want.Seen), $"{fps} fps: the milestones");
            Assert.That(got.Card, Is.EqualTo(want.Card).And.StartsWith("Outrun: EATEN"), $"{fps} fps: the end card");
        }

        /// <summary>he skates off through the head start, boosts, then stands and is caught</summary>
        [TestCaseSource(nameof(Fps))]
        public void AChaseEndsInTheSamePlaceAtAnyFrameRate(int fps)
        {
            bool Keys(Run run, Input input)
            {
                int n = run.Steps.Count;
                input.Skate = n < 1800;
                input.Steer = n >= 600 && n < 1000 ? 0.3 : 0;
                input.Brake = n >= 2000;
                if (n == 1600 && !run.Modes.Outrun.boosting) // once: a short frame can start on the same step
                {
                    run.Modes.Outrun.adrenaline = Outrun.BOOST_COST;
                    run.Modes.BoostKey();
                }
                return false;
            }
            var want = Ride(120, null, Keys);
            Assert.That(want.Seen, Is.EqualTo(new[] { "boost", "caught" }));
            AssertSame(want, Ride(fps, null, Keys), fps);
        }

        /// <summary>he waits at the lift until the monster charges, boards, is followed up the cable and is caught at the top</summary>
        [TestCaseSource(nameof(Fps))]
        public void AChaseUpALiftEndsInTheSamePlaceAtAnyFrameRate(int fps)
        {
            var lift = new LiftLine
            {
                kind = LiftKind.chair, speed = 2.5, riderDrop = 2, length = 316, lateral = new[] { 1.0, 0 }, upFromA = true,
                bottom = new[] { 0.0, 3, 0 }, top = new[] { 0.0, 303, 0 }, towerUp = new[] { 60.0, 160, 260 },
            };
            bool Keys(Run run, Input input)
            {
                var o = run.Modes.Outrun;
                bool board = !run.Seen.Contains("rider on the lift") && o.monsters.Any(m => m.mode == MonsterMode.direct);
                if (board) run.See("boarded with the monster charging");
                return board;
            }
            var want = Ride(120, lift, Keys);
            var milestones = new[] { "boarded with the monster charging", "rider on the lift", "monster on the lift", "caught" };
            Assert.That(want.Seen, Is.EqualTo(milestones));
            AssertSame(want, Ride(fps, lift, Keys), fps);
        }

        /// <summary>one straight lift, its seat 6 m over the snow</summary>
        sealed class OneLift : ILiftNetwork
        {
            readonly LiftLine _lift;
            public OneLift(LiftLine lift) => _lift = lift;

            public LiftLine nearestBoardable(double x, double y, double maxDist) => boardableNear(x, y, maxDist).FirstOrDefault();
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) =>
                Geom2D.Length(_lift.bottom[0] - x, _lift.bottom[1] - y) < maxDist ? new[] { _lift } : Array.Empty<LiftLine>();
            public double rideLength(LiftLine l) => LiftLine.rideLength(l);

            public Vec3 seatAt(LiftLine l, double up, Vec3 o)
            {
                double u = up / rideLength(l);
                o.x = l.bottom[0] + (l.top[0] - l.bottom[0]) * u; o.y = l.bottom[1] + (l.top[1] - l.bottom[1]) * u; o.z = 6;
                return o;
            }
        }
    }
}
