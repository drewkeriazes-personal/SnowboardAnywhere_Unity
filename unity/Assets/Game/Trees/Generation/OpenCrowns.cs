using System;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// How wide a conifer stands on its own. In a stand its neighbours shade off the low boughs and the crown stays narrow; in
    /// the open the boughs keep growing, and the tree is a broad cone to the snow. A lidar's few returns a square metre miss
    /// the thin ends of those boughs, so the record reads an open tree narrow. Judged on the real trees of
    /// docs/compare/vail/back-bowls-sign: half as wide again for their height as the record has them.
    /// </summary>
    public static class OpenCrowns
    {
        /// <summary>the crown cover round a tree under which it stands open, and over which it stands in a closed stand</summary>
        const double Open = 0.12, Closed = 0.5;
        /// <summary>an open tree's radius over the record's; its least and its most as shares of the height</summary>
        const double Wider = 1.35, Least = 0.17, Most = 0.24;

        /// <summary>
        /// The radius (m) to draw a tree h m tall at, from the record's <paramref name="crown"/> and the share of the ground
        /// round it under crowns. Never narrower than the record, and the record's own for a form that is not a spire.
        /// </summary>
        public static double Radius(TreeForm form, double h, double crown, double cover)
        {
            if (!Spire(form)) return crown;
            double t = Math.Max(0, Math.Min(1, (cover - Open) / (Closed - Open))), open = 1 - t * t * (3 - 2 * t);
            double wide = Math.Max(crown, Math.Min(Most * h, Math.Max(Wider * crown, Least * h)));
            return crown + (wide - crown) * open;
        }

        static bool Spire(TreeForm form) => form is TreeForm.Spruce or TreeForm.Fir or TreeForm.Douglas or TreeForm.Hemlock;
    }
}
