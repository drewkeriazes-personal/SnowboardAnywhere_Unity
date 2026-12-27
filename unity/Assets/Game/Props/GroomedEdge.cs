namespace SnowboardAnywhere.Game.Props
{
    /// <summary>how far out from a run's line its groomed snow goes, for what stands on its edge</summary>
    static class GroomedEdge
    {
        const double GroomedMin = 0.35;
        /// <summary>closed forest from this share of canopy</summary>
        public const double Trees = 0.5;

        /// <summary>
        /// the first metre from `from` to `to` out along (sideX, sideY) that is not groomed, or is under trees; null when the
        /// groomed snow goes on past `to`. The mask under it has to be in. `px` is a buffer of 4.
        /// </summary>
        public static double? Find(IPropGround ground, double x, double y, double sideX, double sideY, double from, double to, double[] px)
        {
            for (double d = from; d <= to; d += 1)
            {
                var v = ground.MaskSample(x + sideX * d, y + sideY * d, px);
                if (v[2] <= GroomedMin || v[3] >= Trees) return d;
            }
            return null;
        }
    }
}
