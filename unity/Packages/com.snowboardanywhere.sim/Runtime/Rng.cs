namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Seeded PRNG for anything inside the simulation (mulberry32, sim/Rng.ts). Sim code must draw from this, never a
    /// system random, so a recorded input stream replays the same run. `s` is the state word the traces record. The
    /// world's mulberry32 copies (people/plan.ts, trees/generate.ts, trees/textures.ts `rng`) draw the same sequence,
    /// so they port to this too.
    /// </summary>
    public sealed class Rng
    {
        uint s;
        public Rng(double seed = 1) { s = DetMath.toUint32(seed); }
        public void seed(double seed) { s = DetMath.toUint32(seed); }

        /// <summary>uniform in [0, 1)</summary>
        public double next()
        {
            unchecked
            {
                uint t = s = s + 0x6d2b79f5u;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        static readonly System.Random fresh = new System.Random();

        /// <summary>
        /// A fresh seed, for TS's `(Math.random() * 2 ** 32) >>> 0` fallback when no seed is given (Outrun.start,
        /// the OutOfBounds constructor). Those ports take a seed, so a check passes a fixed one and replays the run.
        /// </summary>
        public static uint freshSeed()
        {
            lock (fresh) return (uint)(fresh.NextDouble() * 4294967296.0);
        }
    }

    /// <summary>world/Clouds.ts `rng`: the LCG its noise textures draw from (s * 1664525 + 1013904223, exact in doubles)</summary>
    public sealed class Lcg
    {
        uint s;
        public Lcg(double seed) { s = DetMath.toUint32(seed); }

        /// <summary>uniform in [0, 1)</summary>
        public double next() => (s = unchecked(s * 1664525u + 1013904223u)) / 4294967296.0;
    }
}
