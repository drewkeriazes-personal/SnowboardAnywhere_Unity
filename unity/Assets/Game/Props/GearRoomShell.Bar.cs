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
        const float BarTop = 1.02f, BarZ = 0.46f, BarDeep = 0.36f, BarHalf = 0.66f;
        static readonly Coat Brass = Coat.Of(Surface.Enamel, "#a9792f", true), Record = Coat.Of(Surface.Enamel, "#0b0b0d", true),
            Label = Coat.Of(Surface.Enamel, "#c8401e", true), Walnut = Coat.Of(Surface.Timber, "#4a2c1c", true),
            Seated = Coat.Of(Surface.Rubber, "#5a2a1c", true);

        /// <summary>a box in the bar's own space: x to the right of those behind it, z to the room</summary>
        void OfBar(Coat coat, Vector3 at, float wide, float tall, float deep, float bevel = 0.006f)
        {
            var bar = LocalSpot.Bar;
            Slab(coat, bar.P(at.x, at.y, at.z), bar.D(wide, 0, 0), V(0, tall, 0), bar.D(0, 0, deep), bevel);
        }

        void BuildBar()
        {
            var bar = LocalSpot.Bar;
            const float thick = 0.055f, front = BarZ + BarDeep / 2 - 0.07f, rail = front + 0.11f, mid = (BarTop - thick) / 2;
            for (int i = 0; i < 2; i++)
                OfBar(Own(Pine).Times(0.85f), V(0, BarTop - thick / 2, BarZ + BarDeep * (i - 0.5f) / 2), 2 * BarHalf, thick,
                    BarDeep / 2 - 0.002f, 0.008f);
            const int planks = 9;
            const float wide = (2 * BarHalf - 0.1f) / planks;
            for (int i = 0; i < planks; i++)
                OfBar(Own(Planks), V(-BarHalf + 0.05f + wide * (i + 0.5f), mid, front), wide - 0.004f, 2 * mid, 0.03f);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (BarHalf - 0.06f);
                OfBar(Hewn, V(x, mid, BarZ - 0.02f), 0.045f, 2 * mid, BarDeep - 0.1f);
                Bar(Brass, bar.P(x, 0.17f, front), bar.P(x, 0.17f, rail), 0.010f);
                Stool(bar.P(side * 0.34f, 0, front + 0.40f));
            }
            Bar(Brass, bar.P(0.02f - BarHalf, 0.17f, rail), bar.P(BarHalf - 0.02f, 0.17f, rail), 0.016f, 14);
            Player(V(0, BarTop, BarZ));
            Speaker(V(0.12f - BarHalf, BarTop, BarZ - 0.02f));
        }

        void Upright(Vector3 at, Coat coat, int sides, params (double, double)[] edge) =>
            _built.Turned(at.ToFloat3(), Vector3.up.ToFloat3(), edge, sides, coat);

        /// <summary>a record on its platter, the arm across it</summary>
        void Player(Vector3 at)
        {
            var bar = LocalSpot.Bar;
            Vector3 On(float x, float y, float z) => bar.P(at.x + x, at.y + y, at.z + z);
            OfBar(Walnut, at + V(0, 0.040f, 0), 0.36f, 0.07f, 0.28f);
            var disc = On(0.03f, 0.076f, 0);
            Upright(disc, Record, 48, (0.126, 0), (0.126, 0.008), (0.122, 0.011), (0.040, 0.011));
            Upright(disc, Label, 32, (0.040, 0.0115), (0.005, 0.0115));
            Upright(disc, Steel, 12, (0.004, 0.011), (0.004, 0.022), (0, 0.023));
            Upright(On(-0.145f, 0.076f, -0.095f), Steel, 20, (0.018, 0), (0.018, 0.022), (0.010, 0.030), (0, 0.030));
            Bar(Steel, On(-0.145f, 0.100f, -0.095f), On(-0.055f, 0.094f, 0.045f), 0.004f, 8);
        }

        /// <summary>a wooden box with its two cones to the room</summary>
        void Speaker(Vector3 at)
        {
            OfBar(Walnut, at + V(0, 0.145f, 0), 0.155f, 0.29f, 0.17f, 0.008f);
            foreach (var (up, r) in new[] { (0.095f, 0.058), (0.215f, 0.030) })
                _built.Turned(LocalSpot.Bar.P(at.x, at.y + up, at.z + 0.085f).ToFloat3(), LocalSpot.Bar.D(0, 0, 1).ToFloat3(),
                    new (double, double)[] { (r + 0.008, 0), (r + 0.006, 0.005), (r, 0.005), (r * 0.4, -0.004), (0, 0.004) }, 28, Record);
        }

        void Stool(Vector3 at)
        {
            float x = at.x, z = at.z;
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
