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
        /// <summary>an open tree's radius over the record's; its least and its most as shares of the height</summary>
        const double Wider = 1.3, Least = 0.18, Most = 0.25;

        /// <summary>
        /// The radius (m) to draw a tree h m tall at, from the record's <paramref name="crown"/> and how closed its stand is
        /// (<see cref="TrimLean.StandGate"/>): the glade trim cuts only where that is over 0, so no cut tree
        /// is widened whole. Never narrower than the record, and the record's own for a form that is not a spire.
        /// </summary>
        public static double Radius(TreeForm form, double h, double crown, double closed)
        {
            if (!Spire(form)) return crown;
            double wide = Math.Max(crown, Math.Min(Most * h, Math.Max(Wider * crown, Least * h)));
            return crown + (wide - crown) * (1 - closed);
        }

        static bool Spire(TreeForm form) => form is TreeForm.Spruce or TreeForm.Fir or TreeForm.Douglas or TreeForm.Hemlock;
    }
}
