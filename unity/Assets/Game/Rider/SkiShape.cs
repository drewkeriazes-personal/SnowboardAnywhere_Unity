using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// A ski's shape from its published sizes, and the meshes made of it: the ski and its binding, in three.js's frame like
    /// every <see cref="RigMesh"/> piece (the tip at -z, the base at y 0 under the boot). Looks only: the sim never reads it.
    /// </summary>
    public readonly struct SkiShape
    {
        /// <summary>A 92 mm all-mountain ski, the Salomon QST 92's widths. The length is what the poses were made for.</summary>
        public static readonly SkiShape AllMountain = new SkiShape(1.7f, 0.128f, 0.092f, 0.116f);

        /// <summary>the submeshes of <see cref="Ski"/>, and of <see cref="Binding"/></summary>
        public const int Top = 0, Dark = 1, Accent = 2, Housing = 0, Lever = 1;
        /// <summary>the boot's sole over the base (m), and half its length</summary>
        public const float Sole = 0.055f, HalfSole = 0.155f;

        /// <summary>where the ski is widest at each end, and its waist, from the tip (0) to the tail (1)</summary>
        const float WideTip = 0.09f, Middle = 0.56f, WideTail = 0.95f;
        /// <summary>how far the ends turn up, and from where. Estimated from side photos, as the thickness is.</summary>
        const float TipRise = 0.06f, TipFrom = 0.18f, TailRise = 0.022f, TailFrom = 0.91f;
        const float Thin = 0.007f, Thick = 0.017f;
        /// <summary>the top sheet's edge is cut back this much</summary>
        const float Bevel = 0.004f;
        /// <summary>half the band's width and the dark line's along each side of it, as shares of the half ski</summary>
        const float HalfBand = 0.75f, Line = 0.16f;

        /// <summary>m; the widths are at the tip, the waist and the tail</summary>
        public float Length { get; }
        public float Tip { get; }
        public float Waist { get; }
        public float Tail { get; }

        public SkiShape(float length, float tip, float waist, float tail) => (Length, Tip, Waist, Tail) = (length, tip, waist, tail);

        /// <summary>half the width at `u`, from the tip (0) to the tail (1)</summary>
        public float HalfWidth(float u)
        {
            if (u < WideTip) return Tip / 2 * Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(1 - u / WideTip, 2.2f)));
            if (u < Middle) return Side(u, Tip, WideTip);
            if (u < WideTail) return Side(u, Tail, WideTail);
            return Tail / 2 * (1 - 0.5f * Mathf.Pow((u - WideTail) / (1 - WideTail), 3));
        }

        /// <summary>the sidecut, from the waist out to `wide` at `at`</summary>
        float Side(float u, float wide, float at) => Mathf.Lerp(Waist, wide, Mathf.Pow((u - Middle) / (at - Middle), 2)) / 2;

        /// <summary>the base over the snow (m)</summary>
        public static float Rise(float u) =>
            TipRise * Mathf.Pow(Mathf.Clamp01(1 - u / TipFrom), 2)
            + TailRise * Mathf.Pow(Mathf.Clamp01((u - TailFrom) / (1 - TailFrom)), 2);

        static float Thickness(float u) => Mathf.SmoothStep(Thin, Thick, Mathf.Min(u, 1 - u) / 0.42f);

        /// <summary>the band's middle across the ski (-1 to 1): over to one side ahead of the boot and back behind it</summary>
        static float BandAt(float u)
        {
            const float Off = 1 + HalfBand + Line;
            return u < 0.5f ? Mathf.Lerp(-Off, Off, Mathf.InverseLerp(0.05f, 0.37f, u))
                : Mathf.Lerp(Off, -Off, Mathf.InverseLerp(0.72f, 0.97f, u));
        }

        /// <summary>the ski, `rows` along it, its band mirrored for the other foot</summary>
        public Mesh Ski(int rows, bool mirrored)
        {
            var shape = this;
            var mesh = new RigMesh();
            float flip = mirrored ? -1 : 1;
            // a point of the outline's side at `u`: `across` of its half width (less `inset`), `down` under the top
            Vector3 At(float u, float across, float inset, float down)
            {
                float w = shape.HalfWidth(u);
                return new Vector3(across * (w - Mathf.Min(inset, w * 0.4f)), Rise(u) + Mathf.Max(0, Thickness(u) - down),
                    (u - 0.5f) * shape.Length);
            }
            void Along(int sub, Vector3 faces, Func<float, Vector3> a, Func<float, Vector3> b) => mesh.Add(sub, Ribbon(rows, faces, a, b));
            // across the top: its colour, the line, the band, the line, its colour
            var cuts = new[] { -9, -HalfBand - Line, -HalfBand, HalfBand, HalfBand + Line, 9 };
            var worn = new[] { Top, Dark, Accent, Dark, Top };
            for (int i = 0; i < worn.Length; i++)
            {
                float from = cuts[i], to = cuts[i + 1];
                Along(worn[i], Vector3.up, u => At(u, flip * Mathf.Clamp(BandAt(u) + from, -1, 1), Bevel, 0),
                    u => At(u, flip * Mathf.Clamp(BandAt(u) + to, -1, 1), Bevel, 0));
            }
            // the base wears the colour too: under a chair it is all you see of a ski
            Along(Top, Vector3.down, u => At(u, -1, 0, 1), u => At(u, 1, 0, 1));
            foreach (float s in new[] { -1f, 1f })
            {
                Along(Top, new Vector3(s, 1, 0), u => At(u, s, Bevel, 0), u => At(u, s, 0, Bevel));
                Along(Dark, new Vector3(s, 0, 0), u => At(u, s, 0, Bevel), u => At(u, s, 0, 1));
            }
            mesh.Add(Dark, Ribbon(2, Vector3.forward, x => At(1, 2 * x - 1, 0, 0), x => At(1, 2 * x - 1, 0, 1))); // the tail's end
            return mesh.Build("ski");
        }

        /// <summary>a strip between two lines that run from 0 to 1, its shading its own, so it meets the next at a hard edge</summary>
        static RigMesh.Piece Ribbon(int rows, Vector3 faces, Func<float, Vector3> a, Func<float, Vector3> b)
        {
            var p = new RigMesh.Piece();
            for (int i = 0; i < rows; i++)
            {
                float u = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * i / (rows - 1)); // closer together at the ends, where it bends
                p.pos.Add(a(u)); p.pos.Add(b(u));
                p.nrm.Add(faces); p.nrm.Add(faces);
                if (i == 0) continue;
                int k = 2 * i;
                foreach (var (q, r, s) in new[] { (k - 2, k, k - 1), (k - 1, k, k + 1) })
                    if (Vector3.Cross(p.pos[r] - p.pos[q], p.pos[s] - p.pos[q]).sqrMagnitude > 1e-14f) p.idx.AddRange(new[] { q, r, s });
            }
            p.Orient();
            p.Normals();
            return p;
        }

        /// <summary>
        /// the binding: a toe piece and a heel piece, each on its track, and the pads the boot stands on; near, also the toe's
        /// wings, the heel's lever and the brake, whose arms lie along the edges while a boot is in. The boot's middle is at z 0.
        /// </summary>
        public Mesh Binding(bool far)
        {
            const float Deck = 0.013f, Track = 0.026f, Toe = -HalfSole, Heel = HalfSole; // Deck: just in the ski, so no gap shows
            var m = new RigMesh();
            void Part(int sub, float x, float chamfer, params Section[] along) => m.Add(sub, Loft(x, chamfer, along));
            Part(Housing, 0, 0.003f, new Section(Toe - 0.085f, Deck, Track, 0.031f), new Section(Toe + 0.09f, Deck, Track, 0.031f));
            Part(Housing, 0, 0.003f, new Section(Heel - 0.12f, Deck, Track, 0.031f), new Section(Heel + 0.1f, Deck, Track, 0.031f));
            Part(Housing, 0, 0.004f, new Section(Toe + 0.012f, Track, Sole, 0.034f), new Section(Toe + 0.07f, Track, Sole, 0.034f));
            Part(Housing, 0, 0.004f, new Section(Heel - 0.075f, Track, Sole, 0.034f), new Section(Heel - 0.004f, Track, Sole, 0.034f));
            Part(Housing, 0, 0.009f, new Section(Toe - 0.078f, Track - 0.002f, 0.044f, 0.017f),
                new Section(Toe - 0.05f, Track - 0.002f, 0.072f, 0.026f),
                new Section(Toe - 0.018f, Track - 0.002f, 0.09f, 0.032f), new Section(Toe + 0.008f, Track - 0.002f, 0.086f, 0.034f));
            Part(Housing, 0, 0.009f, new Section(Heel - 0.006f, Track - 0.002f, 0.093f, 0.029f),
                new Section(Heel + 0.022f, Track - 0.002f, 0.112f, 0.031f),
                new Section(Heel + 0.055f, Track - 0.002f, 0.09f, 0.029f), new Section(Heel + 0.08f, Track - 0.002f, 0.05f, 0.023f));
            if (far) return m.Build("ski binding far");
            Part(Lever, 0, 0.004f, new Section(Heel + 0.016f, 0.1f, 0.121f, 0.019f), new Section(Heel + 0.05f, 0.092f, 0.112f, 0.018f),
                new Section(Heel + 0.105f, 0.084f, 0.095f, 0.015f));
            Part(Lever, 0, 0.004f, new Section(Toe - 0.052f, 0.066f, 0.078f, 0.012f), new Section(Toe - 0.018f, 0.082f, 0.096f, 0.015f));
            float arm = Waist / 2 + 0.006f;
            foreach (float s in new[] { -1f, 1f })
            {
                Part(Housing, s * 0.037f, 0.004f, new Section(Toe - 0.022f, 0.058f, 0.08f, 0.008f),
                    new Section(Toe + 0.03f, 0.058f, 0.074f, 0.005f));
                Part(Housing, s * arm, 0, new Section(Heel - 0.11f, 0.024f, 0.03f, 0.003f),
                    new Section(Heel + 0.09f, 0.03f, 0.036f, 0.003f));
                Part(Housing, s * arm, 0.003f, new Section(Heel + 0.075f, 0.022f, 0.042f, 0.006f),
                    new Section(Heel + 0.13f, 0.03f, 0.046f, 0.005f));
            }
            return m.Build("ski binding");
        }

        /// <summary>a cut across a <see cref="Loft"/>: where along the ski, its bottom and top, and half its width</summary>
        readonly struct Section
        {
            public readonly float Z, Bottom, Top, Half;
            public Section(float z, float bottom, float top, float half) => (Z, Bottom, Top, Half) = (z, bottom, top, half);
        }

        /// <summary>a solid through the sections in order, its middle at `x`, its top edges cut back by `chamfer`, flat shaded</summary>
        static RigMesh.Piece Loft(float x, float chamfer, Section[] along)
        {
            Vector3[] Ring(Section c)
            {
                Vector3 P(float across, float y) => new Vector3(x + across, y, c.Z);
                float shoulder = Mathf.Max(c.Bottom, c.Top - chamfer), top = c.Half - chamfer;
                return chamfer > 0
                    ? new[] { P(-c.Half, c.Bottom), P(-c.Half, shoulder), P(-top, c.Top),
                        P(top, c.Top), P(c.Half, shoulder), P(c.Half, c.Bottom) }
                    : new[] { P(-c.Half, c.Bottom), P(-c.Half, c.Top), P(c.Half, c.Top), P(c.Half, c.Bottom) };
            }
            var p = new RigMesh.Piece();
            void Face(Vector3 inside, params Vector3[] at)
            {
                int k = p.pos.Count;
                var middle = Vector3.zero;
                foreach (var v in at) middle += v / at.Length;
                foreach (var v in at) { p.pos.Add(v); p.nrm.Add(middle - inside); }
                for (int i = 2; i < at.Length; i++) p.idx.AddRange(new[] { k, k + i - 1, k + i });
            }
            Vector3 Heart(Section c) => new Vector3(x, (c.Bottom + c.Top) / 2, c.Z);
            var first = along[0];
            var last = along[along.Length - 1];
            Face(Heart(first) + Vector3.forward, Ring(first));
            Face(Heart(last) - Vector3.forward, Ring(last));
            for (int i = 1; i < along.Length; i++)
            {
                Vector3[] a = Ring(along[i - 1]), b = Ring(along[i]);
                var inside = (Heart(along[i - 1]) + Heart(along[i])) / 2;
                for (int e = 1; e < a.Length; e++) Face(inside, a[e - 1], a[e], b[e], b[e - 1]);
            }
            p.Orient();
            p.Normals();
            return p;
        }
    }
}
