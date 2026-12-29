using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The light of every lamp on the ground, worked out once: a picture from above that all shaders read (LampLight.hlsl), so a
    /// lit run costs one texture read whether it has ten lamps or two hundred, and shows from across the valley. Each cell holds
    /// the lamps' light summed as arrows toward them (Unity axes), whose dot with a surface's normal is what one lamp gives it,
    /// and the plain sum of their strengths, for lamps that face each other. No lamp is shadowed.
    /// </summary>
    public sealed class LampField
    {
        /// <summary>past this a lamp gives nothing (m)</summary>
        public const double Reach = 90;
        /// <summary>a cell's size on a run of ordinary length, and the most cells across a longer one</summary>
        const double Cell = 2;
        const int Most = 1024;
        /// <summary>a lamp's strength: a lit run's snow gets about 0.45, four times the full moon's (URP units)</summary>
        const double Power = 1200;
        /// <summary>how tight the beam is about its aim, and the share that spills everywhere below the lamp: wide, so the snow
        /// between poles 35 m apart keeps a third of the run's average (the evenness slope lighting is built to, 3 to 1)</summary>
        const double Beam = 1.5, Spill = 0.25;
        /// <summary>nothing is lit as if nearer than this to a lamp (m): a floodlight's lens sends less light down at its foot</summary>
        const double Nearest = 20;
        /// <summary>the light is taken this far over the snow (m): boards, lips and riders are lit from it too</summary>
        const double Over = 0.5;
        /// <summary>ground this far under a lamp or lower gets all its light, ground level with it none, with no edge between (m)</summary>
        const double Under = 5;

        /// <summary>the picture's south-west corner (pack metres), its cell (m), and its cells across and up</summary>
        public readonly double X0, Y0, Size;
        public readonly int W, H;
        /// <summary>x, y, z and strength a cell, from the south-west, west to east</summary>
        public readonly float[] Texels;

        /// <param name="height">the ground (pack metres), NaN where there is none</param>
        public LampField(IReadOnlyList<LampPole> poles, Func<double, double, double> height)
        {
            double x1 = double.NegativeInfinity, y1 = x1;
            X0 = Y0 = double.PositiveInfinity;
            foreach (var p in poles)
            {
                X0 = Math.Min(X0, p.X - Reach); Y0 = Math.Min(Y0, p.Y - Reach);
                x1 = Math.Max(x1, p.X + Reach); y1 = Math.Max(y1, p.Y + Reach);
            }
            Size = Math.Max(Cell, Math.Max(x1 - X0, y1 - Y0) / (Most - 1));
            W = (int)Math.Ceiling((x1 - X0) / Size) + 1;
            H = (int)Math.Ceiling((y1 - Y0) / Size) + 1;
            Texels = new float[W * H * 4];
            var ground = new double[W * H];
            for (int i = 0; i < ground.Length; i++) ground[i] = double.NaN;
            foreach (var p in poles) Add(p, height, ground);
        }

        /// <summary>whether a pole can be drawn and lit: it has a height and an aim that is not its own foot</summary>
        public static bool Whole(LampPole p) =>
            p.Height > 0 && p.Aim != null && p.Aim.Length >= 2 && Geom2D.Length(p.Aim[0] - p.X, p.Aim[1] - p.Y) > 0.5;

        void Add(LampPole p, Func<double, double, double> height, double[] ground)
        {
            double foot = height(p.X, p.Y), aimed = height(p.Aim[0], p.Aim[1]);
            if (double.IsNaN(foot) || double.IsNaN(aimed)) return;
            double top = foot + p.Height;
            double ax = p.Aim[0] - p.X, ay = p.Aim[1] - p.Y, az = aimed - top, al = Math.Sqrt(ax * ax + ay * ay + az * az);
            int c0 = Math.Max(0, (int)((p.X - Reach - X0) / Size)), c1 = Math.Min(W - 1, (int)((p.X + Reach - X0) / Size) + 1);
            int r0 = Math.Max(0, (int)((p.Y - Reach - Y0) / Size)), r1 = Math.Min(H - 1, (int)((p.Y + Reach - Y0) / Size) + 1);
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                {
                    int i = r * W + c;
                    double x = X0 + c * Size, y = Y0 + r * Size;
                    if (double.IsNaN(ground[i])) ground[i] = height(x, y);
                    double dx = p.X - x, dy = p.Y - y, dz = top - ground[i] - Over;
                    double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (!(d < Reach) || dz <= 0) continue; // no ground there, too far, or over the lamp
                    double on = Math.Max(0, -(dx * ax + dy * ay + dz * az) / (d * al));
                    double fade = (1 - d * d / (Reach * Reach)) * Math.Min(1, dz / Under);
                    double e = Power * (Spill + (1 - Spill) * Math.Pow(on, Beam)) * fade * fade / Math.Max(d * d, Nearest * Nearest);
                    Texels[i * 4] += (float)(e * dx / d);
                    Texels[i * 4 + 1] += (float)(e * dz / d);
                    Texels[i * 4 + 2] += (float)(e * dy / d);
                    Texels[i * 4 + 3] += (float)e;
                }
        }

        /// <summary>how far the lamps are on for a sun this high (deg): from sunset, whole as civil twilight ends</summary>
        public static double On(double trueSunElevation) => 1 - Geom2D.SmoothStep(trueSunElevation, -6, 0);
    }
}
