using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>Settings > Gameplay > Ghost style: the time trial ghost's aura.</summary>
    public enum GhostStyle { Ice, Heavenly, Fire, Shadow, Smoke }

    /// <summary>
    /// What a style does to the world beyond its look: Fire burns a path down to bare ground (slow, scraping), Ice glazes
    /// an icy path (fast, little grip) and builds small snow piles beside it (bogging, like deep powder)
    /// </summary>
    public enum GhostAbility { None, Melt, Freeze }

    /// <summary>
    /// One ghost style's palette and particles: the body (the outfit tinted, see-through, with a rim and a glow), the
    /// particles off it, the trail on the snow and the HUD's marker colour. The body, particles and trail share it so
    /// they always match.
    /// </summary>
    public sealed class GhostLook
    {
        /// <summary>each outfit colour this far toward <see cref="Tint"/> (linear)</summary>
        public float TintShare { get; private set; }
        public Color Tint { get; private set; }
        public float Opacity { get; private set; }
        public Color Glow { get; private set; }
        /// <summary>the rim's colour, its alpha how solid the silhouette gets; and how tight the rim is (fresnel power)</summary>
        public Color Rim { get; private set; }
        public float RimPower { get; private set; }
        /// <summary>particle colours at birth and death, per second, life (s), rise (m/s), size (m) and spread round the body (m)</summary>
        public Color ParticleStart { get; private set; }
        public Color ParticleEnd { get; private set; }
        public float ParticleRate { get; private set; }
        public float ParticleLife { get; private set; }
        public float ParticleRise { get; private set; }
        public Vector2 ParticleSize { get; private set; }
        /// <summary>the particles grow (smoke) or shrink (flames, sparkles) over their life: end size over start</summary>
        public float ParticleGrowth { get; private set; }
        /// <summary>streaks along their motion (rays) instead of round puffs</summary>
        public bool Stretched { get; private set; }
        /// <summary>added light (glows) rather than blended over (shadow and smoke darken or grey the snow)</summary>
        public bool Additive { get; private set; }
        public Color Trail { get; private set; }
        /// <summary>the HUD marker and the map dot</summary>
        public Color Marker { get; private set; }
        public bool Halo { get; private set; }
        /// <summary>the glowing trail's width (m; 0 the default half metre)</summary>
        public float TrailWidth { get; private set; }
        /// <summary>
        /// the wake: particles left in the world behind the ghost (sparkles, snow spray, smoke), its colours at birth and
        /// death, per second, life (s), size (m), growth over life, rise (m/s), and whether it adds light; rate 0 for none
        /// </summary>
        public Color WakeStart { get; private set; }
        public Color WakeEnd { get; private set; }
        public float WakeRate { get; private set; }
        public float WakeLife { get; private set; }
        public Vector2 WakeSize { get; private set; }
        public float WakeGrowth { get; private set; } = 1;
        public float WakeRise { get; private set; }
        public bool WakeAdditive { get; private set; }
        /// <summary>a pillar of light standing on the ghost (alpha 0: none)</summary>
        public Color Pillar { get; private set; }
        /// <summary>a pool of darkness on the snow round the ghost (alpha 0: none)</summary>
        public Color Pool { get; private set; }
        public GhostAbility Ability { get; private set; }

        static Color Hex(string hex, float a = 1)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out var c)) throw new ArgumentException(hex);
            c.a = a;
            return c;
        }

        /// <summary>Ice, the default, is the ghost as it was (60 % toward #9fd8ff at 0.38, a #2a5a80 glow) with a frosty rim.</summary>
        public static GhostLook Of(GhostStyle s)
        {
            switch (s)
            {
                case GhostStyle.Heavenly:
                    return new GhostLook
                    {
                        TintShare = 0.65f, Tint = Hex("#ffe7a3"), Opacity = 0.42f, Glow = Hex("#6b4a10"),
                        Rim = Hex("#ffd76a", 0.8f), RimPower = 2.2f,
                        ParticleStart = Hex("#fff1b8", 0.7f), ParticleEnd = Hex("#ffcf4a", 0),
                        ParticleRate = 18, ParticleLife = 1.4f, ParticleRise = 1.1f,
                        ParticleSize = new Vector2(0.05f, 0.12f), ParticleGrowth = 0.6f, Stretched = true, Additive = true,
                        Trail = Hex("#ffd76a", 0.8f), TrailWidth = 0.9f, Marker = Hex("#ffd166"), Halo = true,
                        WakeStart = Hex("#fff3c4", 0.9f), WakeEnd = Hex("#ffc93a", 0), WakeRate = 70, WakeLife = 2.4f,
                        WakeSize = new Vector2(0.05f, 0.14f), WakeGrowth = 0.4f, WakeRise = 0.35f, WakeAdditive = true,
                        Pillar = Hex("#ffe08a", 0.35f),
                    };
                case GhostStyle.Fire:
                    return new GhostLook
                    {
                        TintShare = 0.6f, Tint = Hex("#ff8a3d"), Opacity = 0.4f, Glow = Hex("#b5380c"),
                        Rim = Hex("#ffb347", 0.9f), RimPower = 1.6f,
                        ParticleStart = Hex("#ffd15a", 0.8f), ParticleEnd = Hex("#c2200c", 0),
                        ParticleRate = 60, ParticleLife = 0.7f, ParticleRise = 2.2f,
                        ParticleSize = new Vector2(0.06f, 0.22f), ParticleGrowth = 0.25f, Additive = true,
                        // the trail is the melt: wet grey slush, blended over the snow
                        Trail = Hex("#3b4652", 0.5f), Marker = Hex("#ff7a2e"), Ability = GhostAbility.Melt,
                    };
                case GhostStyle.Shadow:
                    return new GhostLook
                    {
                        TintShare = 0.85f, Tint = Hex("#16161d"), Opacity = 0.62f, Glow = Hex("#000000"),
                        Rim = Hex("#000000", 0.95f), RimPower = 1.6f,
                        ParticleStart = Hex("#14141a", 0.45f), ParticleEnd = Hex("#2a2a35", 0),
                        ParticleRate = 26, ParticleLife = 1.2f, ParticleRise = 0.5f,
                        ParticleSize = new Vector2(0.18f, 0.35f), ParticleGrowth = 1.8f,
                        // flat light: a pale wash over the snow that hides its bumps, rather than a dark line
                        Trail = Hex("#c6cbd3", 0.72f), TrailWidth = 3.2f, Marker = Hex("#1f1f2b"),
                        WakeStart = Hex("#0b0b10", 0.55f), WakeEnd = Hex("#1c1c26", 0), WakeRate = 40, WakeLife = 2.6f,
                        WakeSize = new Vector2(0.4f, 0.9f), WakeGrowth = 2.2f, WakeRise = 0.3f,
                        Pool = Hex("#050508", 0.7f),
                    };
                case GhostStyle.Smoke:
                    return new GhostLook
                    {
                        TintShare = 0.9f, Tint = Hex("#b9bec7"), Opacity = 0.12f, Glow = Hex("#202226"),
                        Rim = Hex("#d9dde3", 0.35f), RimPower = 1.4f,
                        ParticleStart = Hex("#c9cdd4", 0.4f), ParticleEnd = Hex("#9aa0a8", 0),
                        ParticleRate = 45, ParticleLife = 2.2f, ParticleRise = 0.35f,
                        ParticleSize = new Vector2(0.35f, 0.6f), ParticleGrowth = 2.6f,
                        Trail = Hex("#c2c6cd", 0.3f), Marker = Hex("#c9cdd4"),
                        // a bank of smoke hanging behind it: hard to see through from close behind
                        WakeStart = Hex("#b4b9c1", 0.6f), WakeEnd = Hex("#9aa0a8", 0), WakeRate = 34, WakeLife = 5.5f,
                        WakeSize = new Vector2(1.4f, 2.6f), WakeGrowth = 2.6f, WakeRise = 0.25f,
                    };
                default:
                    return new GhostLook
                    {
                        TintShare = 0.6f, Tint = Hex("#9fd8ff"), Opacity = 0.38f, Glow = Hex("#2a5a80"),
                        Rim = Hex("#e6f6ff", 0.6f), RimPower = 2.5f,
                        ParticleStart = Hex("#f2fbff", 0.9f), ParticleEnd = Hex("#9fd8ff", 0),
                        ParticleRate = 22, ParticleLife = 0.9f, ParticleRise = 0.25f,
                        ParticleSize = new Vector2(0.025f, 0.06f), ParticleGrowth = 0.3f, Additive = true,
                        Trail = Hex("#9fd8ff", 0.5f), Marker = Hex("#9fd8ff"), Ability = GhostAbility.Freeze,
                        // the spray it throws to either side, settling into its banks
                        WakeStart = Hex("#f4f9ff", 0.8f), WakeEnd = Hex("#e2eefa", 0), WakeRate = 60, WakeLife = 1.3f,
                        WakeSize = new Vector2(0.25f, 0.6f), WakeGrowth = 1.8f, WakeRise = 0.6f,
                    };
            }
        }

        /// <summary>the saved setting (Settings' wire name, "ice" .. "smoke"); missing or unknown is Ice</summary>
        public static GhostStyle Parse(string wire) =>
            Enum.TryParse(wire ?? "", true, out GhostStyle s) && Enum.IsDefined(typeof(GhostStyle), s) ? s : GhostStyle.Ice;
    }
}

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>The ghost's two shaders (in Resources, so a player ships them) and the glow's blend modes.</summary>
    static class GhostMaterials
    {
        public static Shader Body => Resources.Load<Shader>("GhostBody");
        public static Shader Glow => Resources.Load<Shader>("GhostGlow");

        /// <summary>added light, or blended over the scene</summary>
        public static void Blend(Material m, bool additive)
        {
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        }
    }
}
