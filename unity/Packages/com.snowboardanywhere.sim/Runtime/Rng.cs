namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Seeded PRNG for anything inside the simulation (mulberry32, sim/Rng.ts). Sim code must draw from this, never a
    /// system random, so a recorded input stream replays the same run. `s` is the state word the traces record.
    /// </summary>
    public sealed class Rng
    {
        uint s;
        public Rng(double seed = 1) { s = Js.toUint32(seed); }
        public void seed(double seed) { s = Js.toUint32(seed); }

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
    }
}
