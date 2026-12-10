using System;

namespace SnowboardAnywhere.Sim
{
    public enum Crossed { none, @in, @out, hit }

    /// <summary>
    /// FEAT-305: the out of bounds easter egg's dice (sim/OutOfBounds.ts line for line). Each frame the rider's move is
    /// checked against the boundary rope; going over it outward is a crossing, and each crossing rolls once against
    /// `odds`. After a hit COOLDOWN s pass before crossings roll again; a crossing within DEBOUNCE s of the last one is
    /// the same crossing. Coming back in bounds never rolls. The yeti egg that acts on a hit is U-27's.
    /// </summary>
    public sealed class OutOfBounds
    {
        public const double ODDS = 1.0 / 30;
        public const double COOLDOWN = 120; // s after a hit
        const double DEBOUNCE = 3; // s
        /// <summary>a move longer than this in one step is a teleport (the map, a respawn), not a crossing</summary>
        const double JUMP = 40; // m

        public double odds;
        public readonly Rng rng;
        /// <summary>counts, for the checks</summary>
        public int crossings, rolls, hits;
        double x = double.NaN, y = double.NaN;
        double sinceHit = double.PositiveInfinity, sinceCross = double.PositiveInfinity;
        readonly Boundary boundary;

        /// <summary>`seed` null: a random one, as TS's Math.random default</summary>
        public OutOfBounds(Boundary boundary, double odds = ODDS, double? seed = null)
        {
            this.boundary = boundary;
            this.odds = odds;
            rng = new Rng(seed ?? (uint)new Random().Next());
        }

        /// <summary>forget the last position (teleports, the map, a respawn): the next update only sets it</summary>
        public void reset() { x = y = double.NaN; }

        /// <summary>The rider is at (x, y) after `dt` s. `live` false just tracks the position.</summary>
        public Crossed update(double x, double y, double dt, bool live = true)
        {
            sinceHit += dt; sinceCross += dt;
            double x0 = this.x, y0 = this.y;
            this.x = x; this.y = y;
            if (!live || double.IsNaN(x0) || DetMath.hypot(x - x0, y - y0) > JUMP) return Crossed.none;
            double c = boundary.crossing(x0, y0, x, y);
            if (c == 0) return Crossed.none;
            bool fresh = sinceCross > DEBOUNCE;
            sinceCross = 0;
            if (c < 0) return Crossed.@in;
            if (!fresh) return Crossed.@out;
            crossings++;
            if (sinceHit < COOLDOWN) return Crossed.@out;
            rolls++;
            if (rng.next() >= odds) return Crossed.@out;
            hits++; sinceHit = 0;
            return Crossed.hit;
        }
    }
}
