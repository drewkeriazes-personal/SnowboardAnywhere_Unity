using System;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// A species form's crown radius profile, from TS world/trees/generate.ts crownProfile: the tree kit's meshes are built
    /// on it, and the snow brush reads it to find the boughs a rider touches.
    /// </summary>
    public static class CrownProfile
    {
        /// <summary>the share of the widest crown radius at t = 0 (crown base) .. 1 (top)</summary>
        public static double At(TreeForm form, double t)
        {
            switch (form)
            {
                case TreeForm.Spruce: return t < 0.15 ? 0.86 + 0.14 * t / 0.15 : Math.Pow(1 - (t - 0.15) / 0.85, 0.92);
                case TreeForm.Fir: return t < 0.06 ? 0.9 + 0.1 * t / 0.06 : Math.Pow(1 - (t - 0.06) / 0.94, 1.12);
                case TreeForm.Douglas: return t < 0.12 ? 0.85 + 0.15 * t / 0.12 : Math.Pow(1 - (t - 0.12) / 0.88, 0.8);
                case TreeForm.Lodgepole: return Math.Pow(Math.Sin(Math.PI * Math.Min(1, 0.12 + t * 0.95)), 0.7);
                case TreeForm.Hemlock: return t < 0.1 ? 0.88 + 0.12 * t / 0.1 : Math.Pow(1 - (t - 0.1) / 0.9, 0.85);
                case TreeForm.Limber: return t < 0.15 ? 0.8 + 0.2 * t / 0.15 : 0.25 + 0.75 * Math.Pow(1 - (t - 0.15) / 0.85, 0.75);
                case TreeForm.Hardwood: return Math.Sqrt(Math.Max(0, Math.Sin(Math.PI * Math.Min(1, 0.25 + 0.75 * t))));
                default: return 1 - t;
            }
        }
    }
}
