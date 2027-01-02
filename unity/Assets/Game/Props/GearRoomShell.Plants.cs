using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The room's five plants: a fern hung from a rafter, basil on the sill, a pothos trailing off a shelf of its own, a fig by the
    /// logs and a snake plant at the end of the boot bench. Every leaf is a bent, folded blade with a front and a back of its own,
    /// for the room's material draws one side only.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        /// <summary>a leaf: its size (m), how it bends and folds, and its outline from its foot (0) to its tip (1)</summary>
        struct Blade
        {
            public float Length, Half;
            /// <summary>how far it bends away from its face by its tip (rad), the rise of its edges as a share of their distance
            /// from the rib, and how much they ripple</summary>
            public float Droop, Fold, Ripple;
            /// <summary>its width at the foot as a share of the widest, where it is widest, how sharp its tip is (1: a point, less:
            /// round) and how far the lobes beside its stalk reach back, as a share of its length</summary>
            public float Foot, Widest, Tip, Lobe;
            /// <summary>quads along it, and across it (even, for the rib is a line of corners)</summary>
            public int Rows, Columns;
            public Coat Skin, Rib, Edge;
            /// <summary>pale bars across it, as a share of <see cref="Rib"/></summary>
            public float Bars;

            public float Outline(float t)
            {
                if (t < Widest) return Mathf.Lerp(Foot, 1, Mathf.Sin(t / Widest * Mathf.PI / 2));
                return Mathf.Pow(Mathf.Max(0, Mathf.Cos((t - Widest) / (1 - Widest) * Mathf.PI / 2)), Tip);
            }
        }

        static readonly Coat Terracotta = Coat.Of(Surface.Concrete, "#b2633f", true), Glaze = Coat.Of(Surface.Enamel, "#d9cdb4", true),
            SlateGlaze = Coat.Of(Surface.Enamel, "#4a5960", true), Wicker = Coat.Of(Surface.Timber, "#b98f58", true),
            Soil = Coat.Of(Surface.Concrete, "#2c2018", true), Twine = Coat.Of(Surface.Timber, "#cdb88d", true),
            Stalk = Coat.Of(Surface.Rubber, "#6d8a3c", true), FigBark = Coat.Of(Surface.Timber, "#6f5a42", true);
        /// <summary>turn from one leaf to the next up a stem (rad): none stands over the one before</summary>
        const float Golden = 2.39996f;

        /// <summary>the plants' own chance, started again for each: the room's <see cref="Next"/> is shared, in order</summary>
        System.Random _growth;

        float Vary(float lo, float hi) => lo + (hi - lo) * (float)_growth.NextDouble();

        static Vector3 Bearing(float angle) => V(Mathf.Cos(angle), 0, Mathf.Sin(angle));

        void BuildPlants()
        {
            Fern(V(-1.5f, 2.20f, 0.85f), 3.20f);
            Basil(V(-0.30f, Sill + 0.0025f, Back - 0.15f));
            Pothos(V(0.97f, 1.82f, Back - 0.045f));
            Fig(V(3.04f, 0, 0.355f));
            SnakePlant(V(-3.2f, 0, -1.08f));
        }

        /// <summary>a leaf from its foot, `along` its first direction and `face` the side it shows</summary>
        void Leaf(in Blade leaf, Vector3 foot, Vector3 along, Vector3 face, float tone = 1)
        {
            along = along.normalized;
            var side = Vector3.Cross(face, along).normalized;
            face = Vector3.Cross(along, side);
            float step = leaf.Length / leaf.Rows, cos = Mathf.Cos(leaf.Droop / leaf.Rows), sin = Mathf.Sin(leaf.Droop / leaf.Rows);
            int first = _built.Pos.Count, across = leaf.Columns + 1;
            for (int i = 0; i <= leaf.Rows; i++)
            {
                float t = i / (float)leaf.Rows, outline = leaf.Outline(t), half = leaf.Half * outline;
                float bar = leaf.Bars * Mathf.Max(0, Mathf.Sin(i * 2.1f + tone * 40));
                for (int j = 0; j < across; j++)
                {
                    float s = 2f * j / leaf.Columns - 1, out_ = Mathf.Abs(s);
                    float ripple = leaf.Ripple * out_ * Mathf.Sin(t * 11 + s * 2 + tone * 30);
                    var at = foot + side * (s * half) + face * (half * (leaf.Fold * out_ + ripple))
                        - along * (leaf.Lobe * leaf.Length * out_ * (1 - t) * (1 - t));
                    var normal = (face - side * (leaf.Fold * Math.Sign(s))).normalized;
                    // thickest at the rib, closed at the edges
                    var thick = face * (0.008f * leaf.Length * outline * (1 - out_));
                    var coat = leaf.Skin.Mixed(leaf.Rib, j == leaf.Columns / 2 ? 0.5f : bar);
                    if (j == 0 || j == leaf.Columns) coat = coat.Mixed(leaf.Edge, 0.7f);
                    coat = coat.Times(tone);
                    _built.Vert((at + thick).ToFloat3(), normal.ToFloat3(), t * leaf.Length, s * half, coat);
                    _built.Vert((at - thick).ToFloat3(), (-normal).ToFloat3(), t * leaf.Length, s * half, coat.Mixed(leaf.Rib, 0.25f));
                }
                (along, face) = (along * cos - face * sin, face * cos + along * sin);
                foot += along * step;
            }
            for (int i = 0; i < leaf.Rows; i++)
                for (int j = 0; j < leaf.Columns; j++)
                    for (int back = 0; back < 2; back++)
                    {
                        int a = first + 2 * (i * across + j) + back, b = a + 2, c = a + 2 * across, d = c + 2;
                        _built.Face(a, b, d);
                        _built.Face(a, d, c);
                    }
        }

        /// <summary>a pot with a collar round its mouth, and the earth in it</summary>
        void Pot(Coat coat, Vector3 at, float foot, float mouth, float tall)
        {
            const float wall = 0.009f;
            float collar = tall * 0.78f;
            Upright(at, coat, 20, (foot, 0), (mouth * 0.92f, collar), (mouth, collar), (mouth, tall), (mouth - wall, tall),
                (mouth - wall, tall * 0.84f));
            Upright(at, Soil, 16, (mouth - wall, tall * 0.86f), (0, tall * 0.92f));
        }

        /// <summary>a Boston fern in a glazed pot hung by three cords from a hook in the rafter at `hook`</summary>
        void Fern(Vector3 at, float hook)
        {
            _growth = new System.Random(11);
            const float mouth = 0.095f, tall = 0.13f;
            Pot(Glaze, at, 0.06f, mouth, tall);
            Vector3 knot = at + V(0, 0.52f, 0), under = at - V(0, 0.012f, 0);
            Bar(Twine, knot, V(at.x, hook, at.z), 0.004f, 6);
            for (int i = 0; i < 3; i++)
            {
                var rim = at + Bearing(i * 2 * Mathf.PI / 3 + 0.4f) * (mouth + 0.003f) + V(0, tall, 0);
                Bar(Twine, knot, rim, 0.003f, 5);
                Bar(Twine, rim, under, 0.003f, 5);
            }
            Bar(Twine, under + V(0, 0.01f, 0), under - V(0, 0.03f, 0), 0.008f, 6);
            const int fronds = 24;
            for (int i = 0; i < fronds; i++)
            {
                // the young ones stand up in the middle, the old ones hang over the rim
                float old = (i + 0.5f) / fronds, rise = Mathf.Lerp(1.25f, 0.45f, old) + Vary(-0.1f, 0.1f);
                var out_ = Bearing(i * Golden + Vary(-0.2f, 0.2f));
                Frond(at + V(0, tall * 0.9f, 0) + out_ * (mouth * 0.6f * old), out_ * Mathf.Cos(rise) + Vector3.up * Mathf.Sin(rise),
                    Mathf.Lerp(0.25f, 0.42f, old) * Vary(0.9f, 1.1f), Mathf.Lerp(1.5f, 2.15f, old),
                    Coat.Of(Surface.Rubber, "#5f8f3a", true).Mixed(Coat.Of(Surface.Rubber, "#3f6f35", true), old).Times(Vary(0.8f, 1.15f)));
            }
        }

        /// <summary>one frond: a bent rib with leaflets in pairs, each from its own stretch of the rib so that none floats</summary>
        void Frond(Vector3 foot, Vector3 along, float length, float droop, Coat coat)
        {
            const int pairs = 12;
            var side = Vector3.Cross(Vector3.up, along).normalized;
            var face = Vector3.Cross(along, side);
            float step = length / pairs, cos = Mathf.Cos(droop / pairs), sin = Mathf.Sin(droop / pairs);
            for (int i = 0; i < pairs; i++)
            {
                (along, face) = (along * cos - face * sin, face * cos + along * sin);
                var end = foot + along * step;
                float t = (i + 0.5f) / pairs, reach = 0.046f * Mathf.Pow(Mathf.Sin(Mathf.PI * (0.12f + 0.84f * t)), 0.6f);
                foreach (int s in new[] { -1, 1 })
                {
                    // swept to the tip and hanging a little under the rib
                    var tip = foot + (side * s + along * 0.35f - face * Vary(0.1f, 0.4f)) * reach;
                    var full = end + side * (s * reach * 0.55f) + along * (reach * 0.18f);
                    var tint = coat.Times(Vary(0.9f, 1.12f));
                    foreach (int facing in new[] { -1, 1 })
                        _built.Quad(foot.ToFloat3(), tip.ToFloat3(), full.ToFloat3(), end.ToFloat3(), (face * facing).ToFloat3(),
                            along.ToFloat3(), tint);
                }
                foot = end;
            }
        }

        /// <summary>basil in a clay pot and saucer on the window's sill</summary>
        void Basil(Vector3 at)
        {
            _growth = new System.Random(5);
            const float tall = 0.095f;
            Upright(at, Terracotta.Times(0.9f), 20, (0.05f, 0), (0.066f, 0.014f), (0.062f, 0.014f), (0.05f, 0.006f));
            Pot(Terracotta, at + V(0, 0.006f, 0), 0.042f, 0.06f, tall);
            var leaf = new Blade
            {
                Droop = 0.9f, Fold = 0.3f, Foot = 0.15f, Widest = 0.42f, Tip = 0.8f, Rows = 3, Columns = 2,
                Skin = Coat.Of(Surface.Enamel, "#5c9a35", true), Rib = Coat.Of(Surface.Enamel, "#9cc468", true),
                Edge = Coat.Of(Surface.Enamel, "#4b8530", true),
            };
            const int stems = 7;
            for (int i = 0; i < stems; i++)
            {
                var out_ = i == 0 ? Vector3.zero : Bearing(i * 2 * Mathf.PI / (stems - 1) + Vary(-0.25f, 0.25f));
                Vector3 foot = at + V(0, tall * 0.9f, 0) + out_ * 0.022f, top = foot + out_ * Vary(0.035f, 0.055f)
                    + V(0, Vary(0.10f, 0.14f) + (i == 0 ? 0.03f : 0), 0);
                Bar(Stalk, foot, top, 0.0022f, 4);
                float turn = Vary(0, Mathf.PI);
                for (int k = 0; k < 4; k++)
                {
                    float up = (k + 1) / 4f;
                    (leaf.Length, leaf.Half) = (Mathf.Lerp(0.07f, 0.05f, up) * Vary(0.9f, 1.15f), Mathf.Lerp(0.027f, 0.021f, up));
                    foreach (int s in new[] { 0, 1 })
                    {
                        var way = Bearing(turn + k * Mathf.PI / 2 + s * Mathf.PI);
                        Leaf(leaf, Vector3.Lerp(foot, top, up), way + Vector3.up * Mathf.Lerp(0.35f, 0.9f, up), Vector3.up,
                            Vary(0.8f, 1.2f));
                    }
                }
            }
        }

        /// <summary>a pothos on a bracket shelf, its vines over the front edge; `wall`: the middle of its back, at its top</summary>
        void Pothos(Vector3 wall)
        {
            _growth = new System.Random(23);
            const float wide = 0.38f, deep = 0.18f, thick = 0.026f, mouth = 0.075f, tall = 0.115f;
            Slab(Hewn.Times(1.15f), wall - V(0, thick / 2, deep / 2), V(wide, 0, 0), V(0, thick, 0), V(0, 0, deep), 0.005f);
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * (wide / 2 - 0.05f);
                Bar(Iron, wall + V(x, -thick, -0.01f), wall + V(x, -0.14f, -0.01f), 0.006f, 8);
                Bar(Iron, wall + V(x, -0.13f, -0.01f), wall + V(x, -thick, 0.03f - deep), 0.006f, 8);
            }
            var at = wall - V(0, 0, deep / 2);
            Pot(SlateGlaze, at, 0.052f, mouth, tall);
            var leaf = new Blade
            {
                Droop = 0.8f, Fold = 0.22f, Ripple = 0.05f, Foot = 0.5f, Widest = 0.3f, Tip = 0.95f, Lobe = 0.2f, Rows = 3, Columns = 2,
                Skin = Coat.Of(Surface.Enamel, "#4f8a36", true), Rib = Coat.Of(Surface.Enamel, "#b9cf72", true),
                Edge = Coat.Of(Surface.Enamel, "#427a33", true), Bars = 0.3f,
            };
            void Heart(Vector3 foot, Vector3 along, Vector3 face, float size)
            {
                (leaf.Length, leaf.Half) = (size, size * 0.41f);
                Leaf(leaf, foot, along, face, Vary(0.8f, 1.2f));
            }
            var earth = at + V(0, tall * 0.9f, 0);
            for (int i = 0; i < 18; i++)
            {
                float old = (i + 0.5f) / 18;
                var out_ = Bearing(i * Golden);
                var joint = earth + out_ * Mathf.Lerp(0.02f, 0.085f, old) + V(0, Mathf.Lerp(0.12f, 0.04f, old) * Vary(0.85f, 1.15f), 0);
                Bar(Stalk, earth + out_ * 0.02f, joint, 0.0022f, 4);
                Heart(joint, out_ + Vector3.up * Mathf.Lerp(0.5f, 0, old), Vector3.up + out_ * 0.3f, Vary(0.075f, 0.1f));
            }
            // (across the shelf, how far under it the vine reaches, both m): uneven, as they grow
            foreach (var (x, drop) in new[] { (-0.15f, 0.34f), (-0.085f, 0.56f), (-0.01f, 0.24f), (0.06f, 0.43f), (0.14f, 0.18f) })
            {
                var path = new List<Float3>();
                Vector3 edge = V(at.x + x, wall.y + 0.012f, wall.z - deep - 0.012f), rim = at + (V(x, 0, -deep / 2).normalized * mouth)
                    + V(0, tall + 0.012f, 0);
                path.Add(earth.ToFloat3());
                path.Add(rim.ToFloat3());
                path.Add(edge.ToFloat3());
                float phase = Vary(0, 6);
                int steps = Mathf.RoundToInt(drop / 0.042f);
                for (int k = 1; k <= steps; k++)
                {
                    float sway = 0.018f * (Mathf.Sin(k * 0.6f + phase) - Mathf.Sin(phase));
                    var on = edge + V(sway, -0.042f * k, -0.012f * Mathf.Sin(k * 0.8f));
                    path.Add(on.ToFloat3());
                    int s = k % 2 == 0 ? 1 : -1;
                    // smaller to the growing end, each turned out from the vine and hanging to show the room its face
                    Heart(on, V(s * Vary(0.5f, 1), Vary(-0.7f, -0.2f), -0.45f), V(s * 0.25f, 0.5f, -1),
                        Mathf.Lerp(0.085f, 0.05f, k / (float)steps) * Vary(0.9f, 1.1f));
                }
                Heart(path[path.Count - 1].ToVector3(), V(0.1f, -1, -0.2f), Vector3.back, 0.045f);
                _built.Tube(path, 0.0022f, 4, Stalk);
            }
        }

        /// <summary>a fiddle-leaf fig of two stems in a coiled basket, slim enough to stand between the logs and the stones</summary>
        void Fig(Vector3 at)
        {
            _growth = new System.Random(42);
            const float tall = 0.25f, mouth = 0.135f;
            const int coils = 7;
            for (int i = 0; i < coils; i++)
            {
                float low = tall * i / coils, high = tall * (i + 1) / coils, r = mouth - 0.022f * Mathf.Pow(1 - (i + 0.5f) / coils, 2);
                var coil = Wicker.Times(i == 1 || i == 5 ? 0.45f : Vary(0.85f, 1.1f)); // two dyed dark
                Upright(at, coil, 18, (r - 0.004f, low), (r + 0.003f, (low + high) / 2), (r - 0.004f, high));
            }
            Upright(at, Wicker, 18, (mouth - 0.004f, tall), (mouth - 0.018f, tall), (mouth - 0.018f, tall * 0.8f));
            Upright(at, Soil, 16, (mouth - 0.018f, tall * 0.84f), (0, tall * 0.9f));
            var leaf = new Blade
            {
                Droop = 1.15f, Fold = 0.16f, Ripple = 0.1f, Foot = 0.25f, Widest = 0.62f, Tip = 0.5f, Rows = 5, Columns = 4,
                Skin = Coat.Of(Surface.Enamel, "#3f6e33", true), Rib = Coat.Of(Surface.Enamel, "#a5bb6c", true),
                Edge = Coat.Of(Surface.Enamel, "#386330", true),
            };
            foreach (var (foot, lean, top, leaves) in new[]
            {
                (V(-0.02f, 0, -0.025f), V(-0.03f, 0, 0.02f), 1.42f, 21), (V(0.035f, 0, 0.03f), V(-0.02f, 0, 0.05f), 0.95f, 12),
            })
            {
                Vector3 Stem(float t) => at + foot + lean * t + V(0.018f * Mathf.Sin(t * 5), Mathf.Lerp(tall * 0.85f, top, t),
                    0.014f * Mathf.Sin(t * 4 + 1));
                var path = new List<Float3>();
                for (int k = 0; k <= 8; k++) path.Add(Stem(k / 8f).ToFloat3());
                _built.Tube(path, 0.0095f, 7, FigBark);
                for (int i = 0; i < leaves; i++)
                {
                    // big and level low down, small and upright at the growing tip
                    float share = (i + 1f) / leaves, rise = Mathf.Lerp(0.55f, 1.3f, share * share);
                    var out_ = Bearing(i * Golden + top * 3 + Vary(-0.2f, 0.2f));
                    var way = (out_ * Mathf.Cos(rise) + Vector3.up * Mathf.Sin(rise)).normalized;
                    Vector3 on = Stem(Mathf.Lerp(0.28f, 1, share)), joint = on + way * 0.035f;
                    Bar(Stalk, on, joint, 0.0035f, 4);
                    leaf.Length = Mathf.Lerp(0.235f, 0.15f, share * share) * Vary(0.9f, 1.1f);
                    leaf.Half = leaf.Length * Vary(0.35f, 0.41f);
                    Leaf(leaf, joint, way, Vector3.up - out_ * 0.2f, Vary(0.78f, 1.2f));
                }
            }
        }

        /// <summary>a snake plant: stiff upright swords, barred, with a yellow edge</summary>
        void SnakePlant(Vector3 at)
        {
            _growth = new System.Random(8);
            const float tall = 0.22f;
            Pot(Terracotta.Times(0.85f), at, 0.095f, 0.13f, tall);
            var leaf = new Blade
            {
                Fold = 0.35f, Foot = 0.55f, Widest = 0.45f, Tip = 0.75f, Rows = 7, Columns = 4,
                Skin = Coat.Of(Surface.Enamel, "#3d6640", true), Rib = Coat.Of(Surface.Enamel, "#8fa97c", true),
                Edge = Coat.Of(Surface.Enamel, "#cfc468", true), Bars = 0.6f,
            };
            const int swords = 11;
            for (int i = 0; i < swords; i++)
            {
                float outer = (i + 0.5f) / swords;
                var out_ = Bearing(i * Golden);
                (leaf.Length, leaf.Half) = (Mathf.Lerp(0.78f, 0.36f, outer) * Vary(0.9f, 1.1f), Vary(0.026f, 0.034f));
                leaf.Droop = Vary(-0.16f, 0.1f);
                Leaf(leaf, at + V(0, tall * 0.85f, 0) + out_ * (0.075f * Mathf.Sqrt(outer)), Vector3.up + out_ * (0.05f + 0.2f * outer),
                    Bearing(i * Golden + Mathf.PI + Vary(-0.7f, 0.7f)), Vary(0.85f, 1.15f));
            }
        }
    }
}
