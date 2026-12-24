using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// U-20: the TS game's stateless hashes, bit for bit (fixtures/sim/rng-hash-vectors.json). Each takes doubles where
    /// the TS one takes a number, so a caller passes what the TS caller passes and gets JS's ToInt32 on it. The one
    /// exception is <see cref="position01"/>, which replaces TS's sin hash on purpose.
    /// </summary>
    public static class Hash
    {
        /// <summary>the integer mix pack/treeLines.ts `h01` and terrain/Moguls.ts `hash` share</summary>
        static uint mix(double a, double b, double c)
        {
            unchecked
            {
                uint h = (uint)(DetMath.imul(DetMath.toInt32(a), 374761393) + DetMath.imul(DetMath.toInt32(b), 668265263)
                    + DetMath.imul(DetMath.toInt32(c), 1442695041));
                h = (uint)DetMath.imul((int)(h ^ (h >> 13)), 1274126177);
                return h ^ (h >> 16);
            }
        }

        /// <summary>pack/treeLines.ts `h01`: 0..1 in 2^-24 steps</summary>
        public static double treeLine01(double a, double b, double c) => (mix(a, b, c) & 0xffffff) / 16777216.0;

        /// <summary>terrain/Moguls.ts `hash`: -1..1 (MOGUL_GLSL's uint hash)</summary>
        public static double mogul(double ix, double iy, double salt) => (mix(ix, iy, salt) & 0xffff) / 32767.5 - 1;

        /// <summary>
        /// terrain/Terrain.ts `vhash`, 0..1. Its second multiply is a double one, not imul, so it rounds past 2^53
        /// before the bits are taken; this keeps that rounding.
        /// </summary>
        public static double terrain01(double ix, double iy)
        {
            int h = DetMath.toInt32(ix * 374761393 + iy * 668265263);
            double m = (h ^ (int)((uint)h >> 13)) * 1274126177.0;
            uint u = DetMath.toUint32(m);
            return (u ^ (u >> 16)) / 4294967296.0;
        }

        /// <summary>world/trees/species.ts `hash01`: a stable 0..1 of a position (pack metres, rounded to 10 cm) and a salt</summary>
        public static double species01(double x, double y, int salt = 0)
        {
            unchecked
            {
                int h = DetMath.imul(DetMath.toInt32(DetMath.round(x * 10)), 0x27d4eb2d)
                    ^ DetMath.imul(DetMath.toInt32(DetMath.round(y * 10)), 0x165667b1)
                    ^ DetMath.imul(salt + 1, (int)0x9e3779b9);
                return avalanche((uint)h) / 4294967296.0;
            }
        }

        /// <summary>species01's finish (murmur3's fmix32, its first shift 15): every input bit reaches every output bit</summary>
        static uint avalanche(uint h)
        {
            unchecked
            {
                h = (h ^ (h >> 15)) * 0x85ebca6b;
                h = (h ^ (h >> 13)) * 0xc2b2ae35;
                return h ^ (h >> 16);
            }
        }

        /// <summary>FNV-1a over UTF-16 code units (world/people/plan.ts `hashString`)</summary>
        public static uint fnv1a(string s)
        {
            uint h = 0x811c9dc5;
            foreach (char c in s) unchecked { h = (h ^ c) * 0x01000193; }
            return h;
        }

        /// <summary>world/slowSignSites.ts `hash01`: FNV-1a as 0..1 (lift and sign keys)</summary>
        public static double fnv01(string s) => fnv1a(s) / 4294967296.0;

        /// <summary>
        /// FEAT-475: a stable 0..1 (2^-24 steps) of a pack position as stored (float32 x and y), for rock variants and
        /// each tree's snow load. TS used fract(sin(v) * 43758.5453), which differs between platforms' sin; this hashes
        /// the float bits with integer ops only, so it is bit-identical everywhere and TreeKit.hlsl's TreeSnowHashBits
        /// gives the same value on the GPU. It does not match TS's variants (port-decisions.md, #77).
        /// </summary>
        public static double position01(double x, double y)
        {
            unchecked
            {
                uint h = avalanche((uint)BitConverter.SingleToInt32Bits((float)x) + 0x9e3779b9);
                return (avalanche(h ^ (uint)BitConverter.SingleToInt32Bits((float)y)) >> 8) / 16777216.0;
            }
        }

        /// <summary>a rock's variant draw, 0..9999 (world/Rocks.ts `hashIndex`, on <see cref="position01"/>)</summary>
        public static double rockIndex(double x, double y) => Math.Floor(position01(x, y) * 1e4);

        /// <summary>
        /// terrain/rockCover.ts `hash3` (rockShader.ts NOISE_GLSL's hash) in float32 steps, each op rounded to float as
        /// TS's Math.fround does. Done in double then cast, which rounds the same as float math (53 >= 2 * 24 + 2 bits).
        /// </summary>
        public static float rock3(double x, double y, double z)
        {
            float px = f32(fract(f32(f32(x * 0.3183099f) + (double)0.1f)));
            float py = f32(fract(f32(f32(y * 0.3183099f) + (double)0.2f)));
            float pz = f32(fract(f32(f32(z * 0.3183099f) + (double)0.3f)));
            px = f32(px * 17.0); py = f32(py * 17.0); pz = f32(pz * 17.0);
            return f32(fract(f32(f32(f32((double)px * py) * pz) * f32(f32((double)px + py) + pz))));
        }

        static float f32(double v) => (float)v;
        static double fract(double v) => v - Math.Floor(v);
    }
}
