using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The time trial ghost's style (Settings > Gameplay > Ghost style); Challenge bests are kept per style.</summary>
    public enum GhostStyle { Ice, Heavenly, Fire, Shadow }

    public static class GhostStyles
    {
        /// <summary>a saved style's wire name in any case; Ice for none or one this build does not know</summary>
        public static GhostStyle Parse(string wire) =>
            string.Equals(wire, "smoke", StringComparison.OrdinalIgnoreCase) ? GhostStyle.Shadow // Smoke folded into Shadow
            : WireText.ParseOr(wire, GhostStyle.Ice);
    }
}
