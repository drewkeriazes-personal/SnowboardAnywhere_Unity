using System;
using System.Numerics;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// How much of the sky a thing hides from a point of snow, 0 to 1: the share of an evenly bright sky's light on the snow
    /// that comes from where the thing stands. No sun in it. A thing is far enough off to be a simple shape: a plate, a limb, an
    /// upright post or wall, a tree's crown. Shaders/SkyShade.hlsl and Trees/Resources/TreeShade.shader hold the same formulas.
    /// </summary>
    public static class SkyShade
    {
        /// <summary>
        /// what a rider or a built thing really takes of the light it hides: its own side is lit by the sky and the bright snow round
        /// it, and hands some of that back
        /// </summary>
        public const double Dark = 0.75;
        /// <summary>the same for a crown in full needle, which also lets light through; a bare one takes less (its species' share)</summary>
        public const double CrownDark = 0.5;
        /// <summary>a crown's shade ends this many crowns out, fading from half of that, so a forest's map stays cheap to draw</summary>
        public const double CrownReach = 4;
        /// <summary>a plate's corners are kept this far over the snow's plane (m)</summary>
        const float Least = 0.001f;
        /// <summary>a plate whose highest corner is under this over the snow fades out: a sunk board hides nothing (m)</summary>
        const float Sunk = 0.005f;

        /// <summary>
        /// A flat plate about <paramref name="middle"/>, reaching <paramref name="along"/> and <paramref name="across"/> either way,
        /// from <paramref name="p"/> on snow facing <paramref name="up"/> (Lambert's formula for a polygon). What is under the
        /// snow's plane is lifted onto it.
        /// </summary>
        public static float Plate(Vector3 p, Vector3 up, Vector3 middle, Vector3 along, Vector3 across)
        {
            Vector3 m = middle - p;
            float high = 0;
            Vector3 Corner(Vector3 c)
            {
                float h = Vector3.Dot(c, up);
                high = Math.Max(high, h);
                return Vector3.Normalize(c + up * Math.Max(0, Least - h));
            }
            Vector3 a = Corner(m - along - across), b = Corner(m + along - across), c = Corner(m + along + across),
                d = Corner(m - along + across);
            float sum = Edge(a, b, up) + Edge(b, c, up) + Edge(c, d, up) + Edge(d, a, up);
            return (float)(Math.Abs(sum) / (2 * Math.PI)) * Math.Min(1, high / Sunk);
        }

        static float Edge(Vector3 a, Vector3 b, Vector3 up)
        {
            var turn = Vector3.Cross(a, b);
            float sin = turn.Length();
            return MathF.Atan2(sin, Vector3.Dot(a, b)) * Vector3.Dot(turn, up) / Math.Max(sin, 1e-6f);
        }

        /// <summary>
        /// A round limb or pipe from <paramref name="a"/> to <paramref name="b"/>: thin strips of it, each its width times the cosine
        /// over the distance squared, added up along its length
        /// </summary>
        public static float Limb(Vector3 p, Vector3 up, Vector3 a, Vector3 b, float radius)
        {
            a -= p;
            b -= p;
            a += up * Math.Max(0, -Vector3.Dot(a, up));
            b += up * Math.Max(0, -Vector3.Dot(b, up));
            Vector3 way = b - a;
            float length = Math.Max(way.Length(), 1e-4f);
            way /= length;
            float from = Vector3.Dot(a, way), to = from + length;
            Vector3 near = a - way * from; // the limb's line at its nearest
            float off = Math.Max(near.Length(), radius), off2 = off * off;
            float high = Vector3.Dot(near, up), climb = Vector3.Dot(way, up);
            float d0 = off2 + from * from, d1 = off2 + to * to;
            float turned = MathF.Atan2(off * length, off2 + from * to);
            float sum = high * ((to / d1 - from / d0) / (2 * off2) + turned / (2 * off2 * off)) - climb * (1 / d1 - 1 / d0) / 2;
            return Math.Clamp((float)(2 / Math.PI) * radius * off * sum, 0, 1);
        }

        /// <summary>an upright post or tower <paramref name="high"/> m tall, its middle <paramref name="off"/> m away</summary>
        public static double Post(double off, double radius, double high)
        {
            double q = Math.Max(off, radius);
            return Math.Asin(radius / q) / Math.PI * high * high / (high * high + q * q);
        }

        /// <summary>
        /// An upright wall <paramref name="high"/> m tall, <paramref name="off"/> m away square to it, from <paramref name="from"/> to
        /// <paramref name="to"/> m along it; 0 from behind
        /// </summary>
        public static double Wall(double off, double from, double to, double high)
        {
            if (off <= 0 || high <= 0) return 0;
            double top = Math.Sqrt(off * off + high * high);
            return (Math.Atan(to / off) - Math.Atan(from / off) - off / top * (Math.Atan(to / top) - Math.Atan(from / top))) / (2 * Math.PI);
        }

        /// <summary>
        /// A tree <paramref name="off"/> m away: the round underside of its crown (<paramref name="radius"/>, standing
        /// <paramref name="bottom"/> m over the snow), exact, and past its edge the cone that rises to the tip at
        /// <paramref name="top"/>, exact for a crown on the snow and fitted to a count of the sky for one above it
        /// </summary>
        public static double Tree(double off, double radius, double bottom, double top)
        {
            double r2 = radius * radius, o2 = off * off, b2 = bottom * bottom, s = o2 + b2;
            double under = 0.5 * (1 - (s - r2) / Math.Sqrt(Math.Max((s + r2) * (s + r2) - 4 * r2 * o2, 1e-9)));
            if (off <= radius || top <= bottom) return under;
            double cone = (Math.Asin(radius / off) - Math.Acos(Math.Sqrt((o2 - r2) / (o2 + top * top))) * radius / Math.Sqrt(r2 + top * top))
                / Math.PI;
            double past = (off - radius) * (off - radius);
            return under + cone * past / (past + b2 + 1e-9) * (1 - bottom / top);
        }
    }
}
