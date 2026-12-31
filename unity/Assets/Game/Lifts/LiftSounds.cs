using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// What the lifts sound like from the snow: the motor and the wheel at both stations, and the clunk of a grip going over a
    /// tower's wheels, on the rope and at the moment a drawn chair goes over them. A lift that stands still or is not drawn yet
    /// is silent. The lift the rider is on keeps its stations, but its towers are heard once, as the ride's own clunk
    /// (<see cref="RideAudio"/>).
    /// </summary>
    public sealed class LiftSounds
    {
        /// <summary>
        /// s: a clunk falls anywhere in this long round its grip going over the middle of the tower. The grip is on the wheels
        /// about that long, and the chairs hang evenly, so without it a lift would tick like a clock
        /// </summary>
        public const double Scatter = 0.5;
        /// <summary>how many grips knock again on the way off the wheels, and how much quieter</summary>
        const double Twice = 0.3, TwiceLevel = 0.5;

        readonly Func<double> _random;
        readonly List<Line> _lines = new List<Line>();
        double _clock = double.NaN;
        Func<int, bool> _shown;

        /// <param name="random">0 up to 1</param>
        public LiftSounds(Func<double> random) { _random = random; }

        /// <summary>one lift: how far its carriers had moved last frame, and its towers' places on the ropes</summary>
        sealed class Line
        {
            public double Travel = double.NaN;
            public List<double[]> Towers;
            public Pass[] Passes;
        }

        /// <summary>where a rope goes over a tower, and how far round the loop that is (m)</summary>
        readonly struct Pass
        {
            public Pass(V3 at, double round) { At = at; Round = round; }
            public V3 At { get; }
            public double Round { get; }
        }

        /// <summary>
        /// One frame of a network's lifts into <paramref name="world"/>; <paramref name="ridden"/> is the lift the rider is on,
        /// of any kind, or null
        /// </summary>
        public void Step(LiftNetwork lifts, LiftLine ridden, WorldSound world) =>
            Step(lifts.All, _shown ??= lifts.Shown, lifts.Clock, ridden, world);

        /// <summary>the same for these lifts, whose carriers are drawn at <paramref name="clock"/> s, if a lift is shown at all</summary>
        public void Step(IReadOnlyList<LiftRuntime> lifts, Func<int, bool> shown, double clock, LiftLine ridden, WorldSound world)
        {
            bool running = clock > _clock;
            _clock = clock;
            for (int i = 0; i < lifts.Count; i++)
            {
                if (i == _lines.Count) _lines.Add(new Line());
                var (lift, line) = (lifts[i], _lines[i]);
                double travel = lift.Travel(clock), before = line.Travel, moved = travel - before;
                line.Travel = travel;
                if (!running || !shown(i)) continue;
                Stations(lift, i, world);
                // further than that in a frame, or back, is not the rope running: the ride picked a chair, or a screen was up
                if (lift != ridden && moved > 0 && moved <= lift.spacing / 2) Towers(lift, line, before, moved, world);
            }
        }

        static void Stations(LiftRuntime lift, int index, WorldSound world)
        {
            var (level, pitch) = Motor(lift);
            // no two lifts run quite alike, nor the two ends of one
            pitch *= 0.96 + 0.08 * (lift.spacing > 0 ? lift.offset / lift.spacing : 0.5);
            world.Keep(2 * index, WorldSlot.LiftMotor, At(lift.curve[0]), level, pitch);
            world.Keep(2 * index + 1, WorldSlot.LiftMotor, At(lift.curve[lift.curve.Length - 1]), level, pitch * 0.97);
        }

        void Towers(LiftRuntime lift, Line line, double before, double moved, WorldSound world)
        {
            if (line.Towers != lift.towers) // built, or rebuilt on better ground
            {
                line.Towers = lift.towers;
                line.Passes = lift.towers.SelectMany(t => Passes(lift, t)).ToArray();
            }
            double early = Scatter / 2 * lift.speed;
            foreach (var pass in line.Passes)
            {
                if (!world.Carries(WorldSlot.LiftClunk, pass.At) || !GripPasses(lift, pass.Round - early, before, moved)) continue;
                double level = Clunk(lift.kind), delay = Scatter * _random();
                world.Hit(WorldSlot.LiftClunk, pass.At, level, delay);
                if (_random() < Twice) world.Hit(WorldSlot.LiftClunk, pass.At, level * TwiceLevel, delay + 0.35 + 0.4 * _random());
            }
        }

        static IEnumerable<Pass> Passes(LiftRuntime lift, double[] tower)
        {
            double along = lift.AlongCable(tower);
            var o = new double[3];
            foreach (int side in new[] { 1, -1 })
            {
                lift.OnRope(along, side, o);
                yield return new Pass(At(o), side > 0 ? along : 2 * lift.length - along);
            }
        }

        /// <summary>
        /// does a carrier (<see cref="LiftRuntime.CarrierAt(int, double, double[])"/>) go over the point <paramref name="round"/>
        /// m round the loop while they all move <paramref name="moved"/> m on from <paramref name="before"/>?
        /// </summary>
        static bool GripPasses(LiftRuntime lift, double round, double before, double moved)
        {
            double loop = 2 * lift.length, ahead = ((round - before) % loop + loop) % loop;
            double carrier = Math.Floor(ahead / lift.spacing); // the nearest one short of the point
            return carrier < lift.nCarriers && ahead - carrier * lift.spacing < moved;
        }

        /// <summary>a station's level, near a groomed glide at riding speed when you are beside it (BoardMix), and its pitch</summary>
        static (double level, double pitch) Motor(LiftRuntime lift) =>
            lift.kind == LiftKind.carpet ? (0.08, 1.2) : lift.Station switch
            {
                StationKind.Gondola => (0.28, 0.92),
                StationKind.Express or StationKind.SixSeat => (0.25, 1),
                StationKind.Fixed => (0.2, 1.04),
                _ => (0.13, 1.14),
            };

        static double Clunk(LiftKind kind) => kind == LiftKind.gondola ? 0.7 : kind == LiftKind.surface ? 0.25 : 0.6;

        static V3 At(double[] p) => new V3(p[0], p[1], p[2]);
    }
}
