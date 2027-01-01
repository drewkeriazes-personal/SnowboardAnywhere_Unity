using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The bar the local's friends stand behind (<see cref="LocalSpot.Bar"/>): a plank counter with a brass foot rail, stools, and
    /// the record player the room's music comes from, with its speaker.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        const float BarTop = 1.02f, BarZ = 2.02f, BarDeep = 0.36f;
        static readonly Coat Brass = Coat.Of(Surface.Enamel, "#a9792f", true), Record = Coat.Of(Surface.Enamel, "#0b0b0d", true),
            Label = Coat.Of(Surface.Enamel, "#c8401e", true), Walnut = Coat.Of(Surface.Timber, "#4a2c1c", true),
            Seated = Coat.Of(Surface.Rubber, "#5a2a1c", true);

        void BuildBar()
        {
            var (middle, half) = LocalSpot.Bar(_scene);
            const float thick = 0.055f, front = BarZ - BarDeep / 2 + 0.07f;
            for (int i = 0; i < 2; i++)
                Slab(Own(Pine).Times(0.85f), V(middle, BarTop - thick / 2, BarZ + BarDeep * (i - 0.5f) / 2), V(2 * half, 0, 0),
                    V(0, thick, 0), V(0, 0, BarDeep / 2 - 0.002f), 0.008f);
            int planks = Mathf.RoundToInt((2 * half - 0.1f) / 0.13f);
            float wide = (2 * half - 0.1f) / planks;
            for (int i = 0; i < planks; i++)
                Slab(Own(Planks), V(middle - half + 0.05f + wide * (i + 0.5f), (BarTop - thick) / 2, front), V(wide - 0.004f, 0, 0),
                    V(0, BarTop - thick, 0), V(0, 0, 0.03f), 0.005f);
            foreach (int side in new[] { -1, 1 })
            {
                float x = middle + side * (half - 0.06f);
                Slab(Hewn, V(x, (BarTop - thick) / 2, BarZ + 0.02f), V(0.045f, 0, 0), V(0, BarTop - thick, 0), V(0, 0, BarDeep - 0.1f));
                Bar(Brass, V(x, 0.17f, front), V(x, 0.17f, front - 0.11f), 0.010f);
            }
            Bar(Brass, V(middle - half + 0.02f, 0.17f, front - 0.11f), V(middle + half - 0.02f, 0.17f, front - 0.11f), 0.016f, 14);
            Player(V(middle, BarTop, BarZ + 0.01f));
            Speaker(V(middle - half + 0.10f, BarTop, BarZ + 0.03f));
            Stool(middle - 0.5f * half, front - 0.38f);
            if (half > 0.55f) Stool(middle + 0.5f * half, front - 0.42f);
        }

        void Upright(Vector3 at, Coat coat, int sides, params (double, double)[] edge) =>
            _built.Turned(at.ToFloat3(), Vector3.up.ToFloat3(), edge, sides, coat);

        /// <summary>a record on its platter, the arm across it</summary>
        void Player(Vector3 at)
        {
            Slab(Walnut, at + V(0, 0.040f, 0), V(0.36f, 0, 0), V(0, 0.07f, 0), V(0, 0, 0.28f), 0.006f);
            var disc = at + V(-0.03f, 0.076f, 0);
            Upright(disc, Record, 48, (0.126, 0), (0.126, 0.008), (0.122, 0.011), (0.040, 0.011));
            Upright(disc, Label, 32, (0.040, 0.0115), (0.005, 0.0115));
            Upright(disc, Steel, 12, (0.004, 0.011), (0.004, 0.022), (0, 0.023));
            var post = at + V(0.145f, 0.076f, 0.095f);
            Upright(post, Steel, 20, (0.018, 0), (0.018, 0.022), (0.010, 0.030), (0, 0.030));
            Bar(Steel, post + V(0, 0.024f, 0), at + V(0.055f, 0.094f, -0.045f), 0.004f, 8);
        }

        /// <summary>a wooden box with its two cones to the room</summary>
        void Speaker(Vector3 at)
        {
            Slab(Walnut, at + V(0, 0.145f, 0), V(0.155f, 0, 0), V(0, 0.29f, 0), V(0, 0, 0.17f), 0.008f);
            foreach (var (up, r) in new[] { (0.095f, 0.058), (0.215f, 0.030) })
                _built.Turned((at + V(0, up, -0.085f)).ToFloat3(), Vector3.back.ToFloat3(),
                    new (double, double)[] { (r + 0.008, 0), (r + 0.006, 0.005), (r, 0.005), (r * 0.4, -0.004), (0, 0.004) }, 28, Record);
        }

        void Stool(float x, float z)
        {
            const float tall = 0.70f;
            Upright(V(x, tall, z), Seated, 28, (0.150, -0.045), (0.162, -0.030), (0.160, -0.008), (0.140, 0), (0, 0.004));
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    Bar(Iron, V(x + 0.09f * sx, tall - 0.04f, z + 0.09f * sz), V(x + 0.15f * sx, 0, z + 0.15f * sz), 0.011f);
            for (int i = 0; i < 24; i++)
            {
                Vector3 Round(int k) => V(x + 0.172f * Mathf.Cos(k * Mathf.PI / 12), 0.24f, z + 0.172f * Mathf.Sin(k * Mathf.PI / 12));
                Bar(Iron, Round(i), Round(i + 1), 0.008f, 6);
            }
        }
    }
}
