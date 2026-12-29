using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What the season's snowpack leaves showing of the ground's rock. The pack's rock comes from summer pictures and bare
    /// ground, and most of it lies under a winter's snow: snow this deep stays on ground up to about 45 degrees and drifts
    /// over a wall a few metres high, but not over a cliff. Terrain.shader does the same sums
    /// (Shaders/TerrainRockSnow.hlsl; TerrainFarLookTests holds the two together), so the rider grips the rock he sees.
    /// The default value is no snow: every weight comes back as it went in.
    /// </summary>
    public readonly struct RockSnow
    {
        /// <summary>the snow (m) that starts to hide a rock face, and the snow that hides one whole</summary>
        const double DeepFrom = 0.5, DeepFull = 1.2;
        /// <summary>the same for talus, whose blocks stand less high</summary>
        const double TalusFrom = 0.2, TalusFull = 0.7;
        /// <summary>
        /// the slope (radians) across <see cref="Exposure.RIDGE_D"/> m either side from which a face is a cliff, and where it is
        /// one in full: 39 and 47 degrees. At Vail the walls along China Bowl's rim are gentler, Prima Cornice is steeper
        /// </summary>
        const double CliffFrom = 0.68, CliffFull = 0.82;
        /// <summary>
        /// the weight the noise turns into a few small specks (about one part in twelve): what is left of the mask's rock on
        /// slopes past <see cref="Exposure.SteepFrom"/> (easing in over SpeckHalf radians either side), and of a scoured crest
        /// </summary>
        const double Specks = 0.42, SpeckHalf = 0.06, CrestSpecks = 0.38;
        /// <summary>
        /// the weight left of the mask's rock on its steepest ledges, this much (radians) past <see cref="Exposure.SteepFrom"/>, 40 to
        /// 46 degrees: pieces a few metres wide, as the mid-slope outcrop in China Bowl shows in March photos
        /// </summary>
        const double Ledges = 0.6, LedgeFrom = 0.02, LedgeFull = 0.12;
        /// <summary>a face this much steeper than <see cref="Exposure.SteepFrom"/> (radians) holds no snow, however low: 50 to 57 degrees</summary>
        const double SheerFrom = 0.19, SheerFull = 0.32;

        [ThreadStatic] static double[] _aspect;

        /// <summary>how far the snow hides a rock face, a scoured crest and talus, 0..1</summary>
        readonly double _face, _crest, _talus;

        /// <param name="depth">the snow lying here (m)</param>
        /// <param name="cliff">how much of a cliff the ground round here is (<see cref="Cliff"/>)</param>
        public RockSnow(double depth, double cliff)
        {
            _crest = Geom2D.SmoothStep(depth, DeepFrom, DeepFull);
            _face = _crest * (1 - cliff);
            _talus = Geom2D.SmoothStep(depth, TalusFrom, TalusFull);
        }

        /// <summary>
        /// The open ground's snow depth (m) at height <paramref name="z"/>, no canopy taken off, as the shader has none;
        /// <paramref name="nx"/> and <paramref name="ny"/> the unnormalised normal's x and y (its z 1)
        /// </summary>
        public static double Depth(SnowpackState snow, double z, double nx, double ny)
        {
            double l = Geom2D.Length(nx, ny, 1);
            var a = Snowpack.aspectOf(nx / l, ny / l, _aspect ??= new double[2]);
            return Snowpack.snowpackDepth(snow, z, a[0], a[1]);
        }

        /// <summary>
        /// 0..1: a wall too tall for the snow to drift over, from the slope (radians) between heights <paramref name="d"/> m
        /// either side. Coarse chunks average slopes down, so it eases lower with them as <see cref="Exposure.Steep"/> does.
        /// </summary>
        public static double Cliff(double slope, double d)
        {
            double ease = Exposure.SteepFrom(1) - Exposure.SteepFrom(d / Exposure.RIDGE_D);
            return Geom2D.SmoothStep(slope, CliffFrom - ease, CliffFull - ease);
        }

        /// <summary>the mask's rock weight still showing, on ground of this slope (radians) read `res` m apart</summary>
        public double Mask(double rock, double slope, double res)
        {
            double from = Exposure.SteepFrom(res);
            double left = Specks * Geom2D.SmoothStep(slope, from - SpeckHalf, from + SpeckHalf);
            left += (Ledges - left) * Geom2D.SmoothStep(slope, from + LedgeFrom, from + LedgeFull);
            return rock * Math.Max(1 - _face, left);
        }

        /// <summary>the steep face's weight still showing</summary>
        public double Steep(double steep, double slope, double res)
        {
            double from = Exposure.SteepFrom(res);
            return steep * (1 - _face * (1 - Geom2D.SmoothStep(slope, from + SheerFrom, from + SheerFull)));
        }

        /// <summary>the weight of a crest scoured whole</summary>
        public double Crest => Exposure.ScourWeight - (Exposure.ScourWeight - CrestSpecks) * _crest;

        /// <summary>the talus or the mask's scree still showing</summary>
        public double Talus(double scree) => scree * (1 - _talus);
    }
}
