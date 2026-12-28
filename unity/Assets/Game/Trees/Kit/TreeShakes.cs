using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The trees still shivering from the rider (TreeNudge.hlsl draws it): one he brushed shakes near where he touched it, one
    /// whose trunk he hit shakes from top to bottom, with snow on it or not. Keyed by the tree, not by a new contact: where
    /// crowns overlap the deepest one changes from frame to frame, and a tree already going keeps its swing.
    /// </summary>
    public sealed class TreeShakes
    {
        /// <summary>the trees the shader reads (TreeNudge.hlsl TREE_SHAKE_MAX)</summary>
        public const int Max = 8;
        /// <summary>how fast a shiver dies (1/s) and builds (s), and the size under which it is over</summary>
        const double Die = 2.2, Build = 0.04, Over = 0.015;
        /// <summary>m/s: a brush under the first shakes nothing, full from the second; the same for a hit on the trunk</summary>
        const double BrushFrom = 1, BrushFull = 9, HitFrom = 1, HitFull = 7;
        /// <summary>the share of a full shake a touch of the outermost twigs gives</summary>
        const double Graze = 0.45;
        /// <summary>as TreeBrush finds the trunk hit: m past its collider radius</summary>
        const double TrunkReach = 0.7;

        /// <summary>
        /// a shivering tree (pack metres): its base, the time since it began (s), its size 0..1, the way it was pushed (unit), the
        /// contact's height, and how much of it is all of the tree
        /// </summary>
        public struct Shake { public double X, Y, Time, Amp, DirX, DirY, At, All; internal double Want, WantAll; }

        readonly Shake[] shakes = new Shake[Max];
        readonly CrownHit trunk = new CrownHit();
        public int Count { get; private set; }
        public Shake this[int i] => shakes[i];

        /// <summary>
        /// a frame of dt s with the rider at r, in the crown <paramref name="touched"/> (null: in none); active false (on a lift,
        /// a free camera) starts nothing, and what shakes settles
        /// </summary>
        public void Step(in BrushRider r, double dt, bool active, CrownHit touched, ICrownSource trees)
        {
            double speed = Geom2D.Length(r.Vx, r.Vy, r.Vz);
            if (active && double.IsFinite(r.X + r.Y + r.Z + speed))
            {
                if (touched != null && speed > BrushFrom)
                    Stir(r, touched, TreeBrush.Smooth(BrushFrom, BrushFull, speed) * (Graze + (1 - Graze) * touched.Overlap), 0);
                if ((r.LastHit == "wall" || r.LastHit == "graze") && r.HitSpeed > HitFrom
                    && trees.TrunkAt(r.X, r.Y, r.Z, TrunkReach, trunk))
                    Stir(r, trunk, TreeBrush.Smooth(HitFrom, HitFull, r.HitSpeed), 1);
            }
            double die = Math.Exp(-Die * dt), build = 1 - Math.Exp(-dt / Build);
            int kept = 0;
            for (int i = 0; i < Count; i++)
            {
                var s = shakes[i];
                s.Time += dt;
                s.Want *= die;
                s.Amp += (s.Want - s.Amp) * build;
                s.All += (s.WantAll - s.All) * build;
                if (s.Want > Over || s.Amp > Over) shakes[kept++] = s;
            }
            Count = kept;
        }

        /// <summary>shake a tree this hard: a new one, or one already going harder, its swing carrying on from where it is</summary>
        void Stir(in BrushRider r, CrownHit tree, double hard, double all)
        {
            if (hard <= Over) return;
            int i = 0;
            while (i < Count && (Math.Abs(shakes[i].X - tree.X) > 0.1 || Math.Abs(shakes[i].Y - tree.Y) > 0.1)) i++;
            if (i == Count)
            {
                if (Count < Max) Count++;
                else
                {
                    i = 0;
                    for (int j = 1; j < Max; j++) if (shakes[j].Want < shakes[i].Want) i = j;
                    if (shakes[i].Want >= hard) return;
                }
                // pushed the way he goes and off his side
                double ax = tree.X - r.X, ay = tree.Y - r.Y, a = Math.Max(1e-3, Geom2D.Length(ax, ay));
                double v = Math.Max(1e-3, Geom2D.Length(r.Vx, r.Vy));
                double dx = r.Vx / v + ax / a, dy = r.Vy / v + ay / a, d = Math.Max(1e-3, Geom2D.Length(dx, dy));
                shakes[i] = new Shake { X = tree.X, Y = tree.Y, DirX = dx / d, DirY = dy / d, At = tree.At };
            }
            shakes[i].Want = Math.Max(shakes[i].Want, hard);
            shakes[i].WantAll = Math.Max(shakes[i].WantAll, all);
        }
    }
}
