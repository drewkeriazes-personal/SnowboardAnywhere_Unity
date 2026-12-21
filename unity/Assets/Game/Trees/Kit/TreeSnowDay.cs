using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>the day's snow on the trees, as <see cref="TreeSnowDay.OfDay"/> gives it and the tree shaders read it</summary>
    public readonly struct TreeSnowState
    {
        /// <summary>0 bare .. 1 heavy: the load just after the storm, the season's base and the storm's part</summary>
        public readonly double Load;
        /// <summary>the storm's part of <see cref="Load"/>, the only part that sheds</summary>
        public readonly double Storm;
        /// <summary>the share of <see cref="Storm"/> still on the trees (1 just after it), before each tree's own rate</summary>
        public readonly double Keep;
        /// <summary>0..1: how much the sun side has melted back</summary>
        public readonly double Melt;
        /// <summary>0..1: how strongly trees in the ghost band turn into snow ghosts (deep winter)</summary>
        public readonly double Ghost;

        public TreeSnowState(double load, double storm, double keep, double melt, double ghost)
        {
            Load = load; Storm = storm; Keep = keep; Melt = melt; Ghost = ghost;
        }
    }

    /// <summary>
    /// The day's snow on the trees (TS treeSnowUniforms uTreeSnow and uGhostZ, pack z) and one tree's load (treeSnowLoadAt).
    /// The storm's part of the load sheds through the day (<see cref="OfDay"/>), each tree at its own rate (<see cref="LoadFor"/>).
    /// </summary>
    public sealed class TreeSnowDay
    {
        public double Load = 0.4, Storm, Keep = 1, Melt, Ghost, GhostLo = 3450, GhostHi = 3560;

        /// <summary>the night's storm ends at 7 am: the hour the trees start to shed when no storm ended in the session</summary>
        public const double StormEnd = 7;
        /// <summary>
        /// Wind run (m) that sheds the whole load: canopy snow unloads at u / 1.56e5 of itself a second in a wind of u m/s
        /// (Roesch et al. 2001 as CLM5 has it, tech note Hydrology eq. 2.7.14; the best uncalibrated unloading scheme where
        /// wind drives it, Lumbrazo et al. 2022). docs/research/canopy-snow.md's 0.06 / h is this rate at 2.6 m/s.
        /// </summary>
        const double WindRun = 1.56e5;
        /// <summary>the wind (m/s) the research doc's table assumes: its 0.06 / h of wind shedding</summary>
        public const double ReferenceWind = 0.06 * WindRun / 3600;
        /// <summary>
        /// shedding an hour from cold alone (about 0.7 a day, Hedstrom and Pomeroy 1998) and from warm sun (canopy-snow.md
        /// section 4)
        /// </summary>
        const double KCold = 0.03, KWarm = 1.5;

        /// <summary>
        /// Port of TS trees/snow.ts treeSnowState: the day's snow on the trees. The load is the season's base (by
        /// Snow conditions, deeper in mid-winter) topped up by new snow (full at 2/3 of a storm's); the sun side melts back
        /// from late morning to mid-afternoon, far more in spring, under a clear sky, less where new snow lies; snow ghosts
        /// only in deep winter, never in spring. `newSnow` 0..1, `month` 1..12, `hour` local, `clear` 0..1 the sun let through.
        /// Beyond TS: the storm's part sheds with the hours since 7 am, or since it stopped snowing in the session if
        /// sooner (`sinceStorm`, <see cref="StormClock"/>), faster in more `wind` (m/s over the canopy, the day's mean) and in
        /// warm sun. The rime on snow ghosts never sheds.
        /// </summary>
        public static TreeSnowState OfDay(double newSnow, SnowDay day, int month, double hour, double clear,
            double wind = ReferenceWind, double sinceStorm = double.PositiveInfinity)
        {
            double storm = StormLoad(newSnow, day, month), warm = Warm(day);
            double sun = TreeBrush.Smooth(10.5, 15, hour) * (1 - TreeBrush.Smooth(17, 19, hour) * 0.3);
            double melt = TreeBrush.Clamp01(warm * sun * clear * (1 - newSnow));
            double ghost = day == SnowDay.spring ? 0 : TreeBrush.Smooth(0.55, 0.95, WinterDepth(month));
            return new TreeSnowState(BaseLoad(day, month) + storm, storm, KeepAt(hour, warm * clear, wind, sinceStorm), melt, ghost);
        }

        /// <summary>
        /// the storm's part of the load: what new snow adds over the season's base (0..1, 0 on a day with none). It is the
        /// part that sheds through the day and unloads in a gust; the frozen-on base holds (docs/research/canopy-snow.md
        /// section 4).
        /// </summary>
        public static double StormLoad(double newSnow, SnowDay day, int month) =>
            (1 - BaseLoad(day, month)) * TreeBrush.Clamp01(newSnow * 1.5);

        /// <summary>
        /// the midday warmth that drops loaded snow (0..0.3): late morning to mid-afternoon, under a clear sky, more in
        /// spring (research section 5's warm term, on the melt's warmth by snow conditions)
        /// </summary>
        public static double UnloadWarmth(SnowDay day, double hour, double clear) =>
            0.3 * Warm(day) * clear * TreeBrush.Smooth(11, 15, hour);

        /// <summary>how warm the day's snow runs by conditions (TS treeSnowState's `warm`)</summary>
        static double Warm(SnowDay day) => day == SnowDay.spring ? 0.9 : day == SnowDay.mid ? 0.45 : 0.2;

        /// <summary>
        /// the share of the storm's load left at `hour`: exp(-K), K the wind and cold rate times the hours it has shed plus
        /// the warm sun's over the sun hours in that window. Midnight to 7 am reads as the next night's storm (full again), as
        /// the groomers go back to corduroy in DaySnow.Skied.
        /// </summary>
        static double KeepAt(double hour, double warmSun, double wind, double sinceStorm)
        {
            double shed = Math.Min(Math.Max(0, hour - StormEnd), sinceStorm);
            if (!(shed > 0)) return 1;
            double u = wind > 0 ? wind : 0; // a NaN or negative forced wind is still air
            double k = (KCold + u * 3600 / WindRun) * shed + KWarm * warmSun * (SunHours(hour) - SunHours(hour - shed));
            return Math.Exp(-k);
        }

        /// <summary>hours of sun on the boughs by `h`: the integral of the sun-side melt's smooth(10.5, 15, h) ramp</summary>
        static double SunHours(double h)
        {
            double t = TreeBrush.Clamp01((h - 10.5) / 4.5), t3 = t * t * t;
            return 4.5 * (t3 - t3 * t / 2) + Math.Max(0, h - 15);
        }

        /// <summary>how deep in the winter a month is: 1 January to March, 0.7 in December (early season), 0 in summer</summary>
        static double WinterDepth(int month) => month >= 1 && month <= 12 ? WinterByMonth[month - 1] : 0;
        static readonly double[] WinterByMonth = { 1, 1, 1, 0.75, 0.4, 0.15, 0, 0, 0, 0.15, 0.6, 0.7 };

        /// <summary>the season's base load before any new snow, deeper in mid-winter (less so in spring)</summary>
        static double BaseLoad(SnowDay day, int month) =>
            BaseLoad(day) * (0.4 + 0.6 * WinterDepth(month) * (day == SnowDay.spring ? 0.6 : 1));

        /// <summary>the load on the trees at the base of the season, before any new snow</summary>
        static double BaseLoad(SnowDay day) => day == SnowDay.fresh ? 0.55 : day == SnowDay.spring ? 0.12 : 0.35;

        /// <summary>
        /// The load on a tree based at (x, y, z) (pack metres), 0..1, as the shader gives it (TreeKit.hlsl
        /// TreeSnowLoad): the day's load +-15 % by the tree, or the snow-ghost load in the ghost band. The tree's share
        /// is <see cref="Hash.position01"/>, not TS's sin hash (#77), so it is the same on every platform and on the GPU.
        /// </summary>
        public double LoadAt(double x, double y, double z) => LoadFor(Hash.position01(x, y), z);

        /// <summary>
        /// the load of a tree based at height z whose hash share is h (0..1): TS treeSnowLoadAt after its hash. The storm's
        /// part is shed at the tree's own rate, Keep^(0.7 .. 1.3), from a second draw off the hash (13 h mod 1, exact in
        /// double for h in 2^-24 steps, as the shader's integer form is), so some trees go bare first; the same h as the
        /// +-15 % would cancel it out.
        /// </summary>
        public double LoadFor(double h, double z)
        {
            double g = Ghost * TreeBrush.Smooth(GhostLo, GhostHi, z + (h - 0.5) * 50);
            double load = Load - Storm * (1 - Math.Pow(Keep, ShedRate(h)));
            return Math.Max(TreeBrush.Clamp01(load * (0.85 + 0.3 * h)), g);
        }

        /// <summary>the tree's shed rate, 0.7 .. 1.3, for hash share h</summary>
        public static double ShedRate(double h) => 0.7 + 0.6 * (h * 13 % 1);
    }

    /// <summary>
    /// The day hours the trees have shed since it last snowed in the session: none until it snows, 0 while it snows (storm
    /// or flurries), then the day hours each frame advances. The ride passes <see cref="StandInHoursPerSecond"/> x its
    /// seconds until a running game clock gives the day hours a frame moves.
    /// </summary>
    public sealed class StormClock
    {
        /// <summary>shortcut: day hours a real second while the day's clock stands still (an hour every 5 minutes, the
        /// research doc's session rule); the running game clock replaces it</summary>
        public const double StandInHoursPerSecond = 12 / 3600.0;

        public double Hours { get; private set; } = double.PositiveInfinity;

        public double Step(bool snowing, double dayHours) => Hours = snowing ? 0 : dayHours > 0 ? Hours + dayHours : Hours;
    }
}
