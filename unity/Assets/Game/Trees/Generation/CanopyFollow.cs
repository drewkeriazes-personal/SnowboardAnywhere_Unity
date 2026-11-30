using System;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// FEAT-330 (TS world/Sky.ts Environment.updateCanopy): the canopy score the light is at, eased toward the pack's score
    /// under the viewer (PackReader.CanopyAt) over about 2 s, so riding into a glade fades instead of popping; a move of
    /// JumpM or more (a teleport, a new spot) or dt &lt;= 0 sets it at once. The sky applies it (U-56 SkyLight.SetCanopy).
    /// </summary>
    public sealed class CanopyFollow
    {
        public const double Rate = 1.5, JumpM = 150;
        double fx = double.NaN, fy = double.NaN;

        /// <summary>the canopy score now, 0 in the open .. 1 under a dense canopy</summary>
        public double Value { get; private set; }

        public double Update(double target, double dt, double x, double y)
        {
            bool jump = !(Math.Sqrt((x - fx) * (x - fx) + (y - fy) * (y - fy)) < JumpM);
            fx = x; fy = y;
            double c = jump || dt <= 0 ? target : Value + (target - Value) * Math.Min(1, dt * Rate);
            return Value = Math.Min(1, Math.Max(0, c));
        }
    }
}
