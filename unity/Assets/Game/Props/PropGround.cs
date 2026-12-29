using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: what the props read of the pack (TS Pack.terrainHeight, finestRes and the surface mask), so a test can stand
    /// them on an analytic ground. Height is NaN where nothing has loaded, as TS terrainHeight is.
    /// </summary>
    public interface IPropGround
    {
        double Height(double x, double y);
        /// <summary>false past the pack's bounds: some bare ground may load there, but no trees or snow, and nobody rides it</summary>
        bool OnMap(double x, double y);
        double FinestRes(double x, double y);
        /// <summary>false with no mask, or before the tile under (x, y) is in</summary>
        bool MaskHas(double x, double y);
        double[] MaskSample(double x, double y, double[] o);
        bool HasMask { get; }
    }

    /// <summary>the pack's DEM (the ground the terrain draws until U-41 adds the trench and bumps) and its surface mask</summary>
    public sealed class PackGround : IPropGround
    {
        readonly PackReader pack;
        public PackGround(PackReader pack) { this.pack = pack; }
        public double Height(double x, double y) => pack.TryHeight(x, y, 0, out double h) ? h : double.NaN;
        public bool OnMap(double x, double y) => pack.Meta.Bounds.Contains(x, y);
        public double FinestRes(double x, double y) => pack.FinestRes(x, y);
        public bool HasMask => pack.Mask != null;
        public bool MaskHas(double x, double y) => pack.Mask != null && pack.Mask.Has(x, y);
        public double[] MaskSample(double x, double y, double[] o) => pack.Mask.SampleBilinear(x, y, o);
    }
}
