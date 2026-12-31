using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The time trial ghost's style (Settings > Gameplay > Ghost style); Challenge bests are kept per style.</summary>
    public enum GhostStyle { Ice, Heavenly, Fire, Shadow }

    /// <summary>
    /// What a style does to the world beyond its look: Fire burns a path down to bare ground (slow, scraping), Ice glazes
    /// an icy path between rideable snow banks (a luge run), Heavenly's glowing trail pushes a rider on it along
    /// </summary>
    public enum GhostAbility { None, Melt, Freeze, Boost }

    public static class GhostStyles
    {
        public static GhostAbility AbilityOf(GhostStyle? style) => style switch
        {
            GhostStyle.Fire => GhostAbility.Melt,
            GhostStyle.Ice => GhostAbility.Freeze,
            GhostStyle.Heavenly => GhostAbility.Boost,
            _ => GhostAbility.None,
        };

        /// <summary>a saved style's wire name in any case; Ice for none or one this build does not know</summary>
        public static GhostStyle Parse(string wire) =>
            string.Equals(wire, "smoke", StringComparison.OrdinalIgnoreCase) ? GhostStyle.Shadow // Smoke folded into Shadow
            : WireText.ParseOr(wire, GhostStyle.Ice);
    }
}
