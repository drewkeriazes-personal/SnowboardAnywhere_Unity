using System;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// What a built thing is made of. The number travels in the vertex colour's alpha and picks the slice of the shared
    /// texture arrays (<see cref="BuiltSurfaces.Textures"/>) in World/Shaders/Surface.hlsl; the colour is the tint.
    /// </summary>
    public enum Surface { Siding, Timber, Stucco, Stone, Shingle, Ribbed, Enamel, Galvanized, Concrete, Rubber, WornPaint, Glass, Snow }

    /// <summary>how one surface is drawn: its texture's repeat (m), how metal it is, its relief and its roughness</summary>
    public readonly struct SurfaceLook
    {
        public readonly float Repeat, Metallic, Relief, Roughness;

        public SurfaceLook(float repeat, float metallic, float relief, float roughness)
        {
            Repeat = repeat; Metallic = metallic; Relief = relief; Roughness = roughness;
        }
    }

    /// <summary>the one table of surfaces, read by the shader (as globals), the preview and the tests</summary>
    public static class BuiltSurfaces
    {
        /// <summary>the texture sets in slice order (tools/built/prep_textures.py); glass and snow, after them, have none</summary>
        public static readonly string[] Textures =
        {
            "siding", "timber", "stucco", "stone", "shingle", "ribbed", "enamel", "galvanized", "concrete", "rubber", "wornpaint",
        };

        static readonly SurfaceLook[] Looks =
        {
            new SurfaceLook(0.9f, 0, 1, 1), // eight boards a repeat: 11 cm, a common lap
            new SurfaceLook(0.6f, 0, 0.8f, 1.35f),
            new SurfaceLook(2.4f, 0, 0.8f, 1.1f),
            new SurfaceLook(2.2f, 0, 1, 1.3f),
            new SurfaceLook(1.6f, 0, 1, 1.15f),
            new SurfaceLook(1.8f, 0, 1, 1),
            new SurfaceLook(0.5f, 0, 0.5f, 0.75f),
            new SurfaceLook(1.2f, 0.7f, 0.8f, 1.7f), // zinc weathers to a dull grey, never a mirror
            new SurfaceLook(2, 0, 0.9f, 1.5f),
            new SurfaceLook(0.25f, 0, 0.6f, 1.1f),
            new SurfaceLook(1.3f, 0, 0.7f, 2.4f),
            new SurfaceLook(1, 0, 0, 0.06f),
            new SurfaceLook(1, 0, 0, 0.85f),
        };

        public static int Count => Looks.Length;

        public static SurfaceLook Look(Surface s) => Looks[(int)s];
    }

    /// <summary>a surface and its tint (linear), with whether snow is kept off it (a seat, a rail's top, under a roof)</summary>
    public readonly struct Coat
    {
        public readonly Surface Surface;
        public readonly float R, G, B;
        public readonly bool Swept;

        public Coat(Surface surface, float r, float g, float b, bool swept = false)
        {
            Surface = surface; R = r; G = g; B = b; Swept = swept;
        }

        /// <summary>the tint as an sRGB hex, "#b08a4a", as a paint picked off a photo is written</summary>
        public static Coat Of(Surface surface, string hex, bool swept = false)
        {
            float Channel(int at) => Linear(Convert.ToInt32(hex.Substring(at, 2), 16) / 255.0);
            return new Coat(surface, Channel(1), Channel(3), Channel(5), swept);
        }

        static float Linear(double c) => (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));

        public Coat Times(double k) => new Coat(Surface, (float)(R * k), (float)(G * k), (float)(B * k), Swept);
        /// <summary>this surface with `share` of another's colour mixed in</summary>
        public Coat Mixed(Coat o, double share)
        {
            float k = (float)share;
            return new Coat(Surface, R + (o.R - R) * k, G + (o.G - G) * k, B + (o.B - B) * k, Swept);
        }

        public Coat Clear() => new Coat(Surface, R, G, B, true);

        /// <summary>the vertex colour's alpha: twice the surface's number, plus one where snow is kept off</summary>
        public float Alpha => (2 * (int)Surface + (Swept ? 1 : 0)) / 255f;
    }
}
