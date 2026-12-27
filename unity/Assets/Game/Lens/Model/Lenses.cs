using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// U-58: TS world/Lens.ts (FEAT-130) in plain C#: the lens table, Auto, and the uniforms the lens pass takes. Warm lenses
    /// filter out blue so the snow's shading shows in flat light; mirrors cut the light on bright days.
    /// </summary>
    public static class Lenses
    {
        public sealed class Spec
        {
            /// <summary>transmission per channel (normalised to unit luminance in <see cref="Uniforms"/>)</summary>
            public readonly double[] Tint;
            /// <summary>overall light against no lens, as a plain gain</summary>
            public readonly double Brightness;
            /// <summary>local contrast exponent (detail against its neighbourhood) and mid-tone exponent (that against the wider view)</summary>
            public readonly double Local, Mid;
            /// <summary>what the lens looks like from outside, 0xRRGGBB: the rider's goggles and the DualSense lightbar</summary>
            public readonly int Swatch;
            /// <summary>a mirror coating, which shines more than a plain tint</summary>
            public readonly bool Mirror;

            public Spec(int swatch, double r, double g, double b, double brightness, double local, double mid, bool mirror = false)
            {
                Mirror = mirror;
                Swatch = swatch;
                Tint = new[] { r, g, b };
                Brightness = brightness;
                Local = local;
                Mid = mid;
            }
        }

        public static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>
        {
            ["rose"] = new Spec(0xf0567e, 1.0, 0.68, 0.62, 1.06, 1.1, 0.45),
            ["orange"] = new Spec(0xff8a00, 1.0, 0.72, 0.4, 1.0, 0.9, 0.35),
            ["yellow"] = new Spec(0xffd23f, 1.0, 0.9, 0.42, 1.12, 1.3, 0.5),
            ["green"] = new Spec(0x27b46a, 0.96, 1.0, 0.84, 0.72, 0.5, 0.2, mirror: true),
            ["blue"] = new Spec(0x2f7bff, 0.84, 0.92, 1.0, 0.58, 0.2, 0.1, mirror: true),
            ["purple"] = new Spec(0x9b5cff, 1.0, 0.84, 0.94, 0.62, 0.45, 0.2, mirror: true),
            ["clear"] = new Spec(0xdfe7ea, 1, 1, 1, 1, 0, 0),
            ["off"] = new Spec(0xff8a00, 1, 1, 1, 1, 0, 0, mirror: true),
        };

        /// <summary>the setting's values in TS order (LENS_ORDER)</summary>
        public static readonly string[] Settings = { "auto", "rose", "orange", "yellow", "green", "blue", "purple", "clear", "off" };

        static readonly double[] Luma = { 0.2126, 0.7152, 0.0722 };

        /// <summary>the lens a rider picks for the light (TS autoLens): <paramref name="weather"/> the cloud cover, <paramref name="sunY"/> the sine of the sun's elevation</summary>
        public static string Auto(string weather, double sunY)
        {
            if (sunY < -0.03) return "clear";
            if (weather == "storm" || weather == "flurries") return "yellow";
            if (weather == "overcast" || weather == "broken") return "rose";
            if (sunY < 0.2) return "orange";
            if (weather == "off") return "blue";
            if (weather == "cirrus" || weather == "few" || weather == "sunnysnow") return "purple";
            return "green";
        }

        /// <summary>the lens worn for a setting (TS resolveLens: none or unknown is rose)</summary>
        public static string Resolve(string setting, string weather, double sunY)
        {
            if (string.IsNullOrEmpty(setting)) return "rose";
            if (setting == "auto") return Auto(weather, sunY);
            return Specs.ContainsKey(setting) ? setting : "rose";
        }

        /// <summary>
        /// the swatch of the lens worn; null (nothing rendered through the lens yet) or an unknown id is off's orange,
        /// the goggles' colour before TS RiderView.setLens first runs
        /// </summary>
        public static int Swatch(string lens) => (lens != null && Specs.TryGetValue(lens, out var s) ? s : Specs["off"]).Swatch;

        /// <summary>
        /// how the lens shines from outside (TS RiderView.setLens): mirrors most, a plain tint shows its colour, and off (or
        /// an unknown id) keeps the classic orange mirror
        /// </summary>
        public static (float metallic, float smoothness) Finish(string lens)
        {
            if (lens == null || lens == "off" || !Specs.TryGetValue(lens, out var s)) return (0.4f, 0.8f);
            return s.Mirror ? (0.6f, 0.88f) : (lens == "clear" ? 0.1f : 0.3f, 0.82f);
        }

        /// <summary>the pass runs (TS GoggleLens.active: not off or clear, and some strength)</summary>
        public static bool Active(string lens, double strength) => lens != "off" && lens != "clear" && strength > 0.001;

        public struct Uniform
        {
            public double[] Tint, W;
            public double Gain, Local, Mid;
        }

        /// <summary>TS GoggleLens.updateLens: the tint at unit luminance blended toward clear by strength, its luminance weights, the gain and exponents</summary>
        public static Uniform Uniforms(string lens, double strength)
        {
            var L = Specs[lens];
            double y = 0;
            for (int i = 0; i < 3; i++) y += L.Tint[i] * Luma[i];
            var u = new Uniform { Tint = new double[3], W = new double[3] };
            for (int i = 0; i < 3; i++)
            {
                u.Tint[i] = 1 + (L.Tint[i] / y - 1) * strength;
                u.W[i] = u.Tint[i] * Luma[i];
            }
            u.Gain = 1 + (L.Brightness - 1) * strength;
            u.Local = L.Local * strength;
            u.Mid = L.Mid * strength;
            return u;
        }

        /// <summary>TS GoggleLens.updateSize: the two blur mip levels (about a fortieth of the height, then 8x wider) for a target size</summary>
        public static (double lod1, double lod2) Lods(int w, int h)
        {
            int maxLod = (int)Math.Floor(Math.Log(Math.Max(w, h), 2));
            double lod1 = Math.Min(maxLod - 3, Math.Max(1, Math.Log(h / 40.0, 2)));
            return (lod1, Math.Min(maxLod, lod1 + 3));
        }
    }
}
