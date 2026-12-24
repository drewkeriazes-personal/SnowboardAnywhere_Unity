namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The low, soft mounds skiers push up on a busy groomed run through the day. The pack says where and how strongly
    /// (`afternoonBumps`), the clock how far they have grown (<see cref="DemGround.Afternoon"/>). Unity-only (no TS twin): the
    /// mogul field's own lines down the fall line (<see cref="Moguls"/>), with none of its shelves or steep faces.
    /// </summary>
    public static class AfternoonBumps
    {
        /// <summary>how high a big mound stands over its trough, fully grown (m); a rare one is a third higher</summary>
        public const double Height = 0.28;
        /// <summary>
        /// how much longer and wider they are than moguls: turns on a groomer are longer. About 9 m from crest to crest, so at
        /// 15 m/s the snow falls away at under 2 g
        /// </summary>
        const double Spread = 2;
        /// <summary>uneven like moguls, and round: no shelf, no tightening on the steep, no steep downhill side</summary>
        static readonly MogulShape Shape = new MogulShape(1, 0.4, 0.3, 0, 0.2, 0, 0);
        /// <summary>the gentle slope they are sized for, whatever the pitch: the pack's strength already follows the pitch</summary>
        const double Slope = 0.1;
        static readonly double Tall = Height / Moguls.mogulSize(Slope);

        /// <summary>
        /// their height (m) at pack (x, y) where they are `strength` (0..1) strong; `fallX, fallY` points down the hill
        /// </summary>
        public static double At(double x, double y, double strength, double fallX, double fallY)
        {
            Down(ref fallX, ref fallY);
            return Tall * Moguls.mogulHeight(Shape, x / Spread, y / Spread, strength, fallX, fallY, 0);
        }

        /// <summary><see cref="At"/> and its slope: [height, dh/dx, dh/dy] into `o`</summary>
        public static void Grad(double x, double y, double strength, double fallX, double fallY, double[] o)
        {
            Down(ref fallX, ref fallY);
            Moguls.mogulHeightGrad(Shape, x / Spread, y / Spread, strength, fallX, fallY, 0, o);
            o[0] *= Tall; o[1] *= Tall / Spread; o[2] *= Tall / Spread;
        }

        static void Down(ref double fallX, ref double fallY)
        {
            double l = Geom2D.Length(fallX, fallY);
            if (l < 1e-6) return; // flat: the field picks its own direction
            fallX *= Slope / l; fallY *= Slope / l;
        }
    }
}
