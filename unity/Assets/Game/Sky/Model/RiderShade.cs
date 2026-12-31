using System;
using System.Numerics;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>where the rider's joints are (metres, y up), and what he rides: one board, or two skis</summary>
    public struct RiderJoints
    {
        public Vector3 Head, Chest, Hips;
        /// <summary>left, then right</summary>
        public (Vector3 Knee, Vector3 Ankle, Vector3 Elbow, Vector3 Hand) Left, Right;
        /// <summary>the board's middle and how far it reaches either way along and across; a second plate for the other ski</summary>
        public (Vector3 Middle, Vector3 Along, Vector3 Across) Plate, Second;
        public bool TwoPlates;
    }

    /// <summary>
    /// The sky the rider hides from the snow round him: his limbs and the board, as the snow's shaders work it out in each pixel
    /// near him (Shaders/SkyShade.hlsl, <see cref="Share"/> is the same sum).
    /// </summary>
    public sealed class RiderShade
    {
        public const int Limbs = 10, Plates = 2;
        /// <summary>past this from his middle he hides nothing; it fades out over the last part of the way (m)</summary>
        public const float Reach = 6, FadeFrom = 3.6f;
        /// <summary>
        /// in the air his patch stays readable: he is taken lower by this share of his height over the snow, counted up to
        /// <see cref="LingerTo"/> m. 0 is what the sky alone would leave
        /// </summary>
        public const float Linger = 0.4f, LingerTo = 4;
        /// <summary>a lowest part this near the snow is on it, not in the air (m)</summary>
        const float OnSnow = 0.05f;
        /// <summary>a limb's edge behind the board blurs by this share of its size</summary>
        public const float Blur = 0.6f;

        /// <summary>each limb's end and radius, then its other end: two rows a limb</summary>
        public readonly Vector4[] Limb = new Vector4[Limbs * 2];
        /// <summary>each plate's middle, reach along and reach across: three rows a plate</summary>
        public readonly Vector4[] Plate = new Vector4[Plates * 3];
        public int PlateCount { get; private set; }
        public Vector3 Middle { get; private set; }

        /// <summary>
        /// Takes the pose in, over snow through <paramref name="ground"/> facing <paramref name="up"/>;
        /// <paramref name="linger"/> is <see cref="Linger"/>, or 0 for the sky's own share
        /// </summary>
        public void Set(in RiderJoints j, Vector3 ground, Vector3 up, float linger = Linger)
        {
            int n = 0;
            void Add(Vector3 a, Vector3 b, float radius)
            {
                Limb[n++] = new Vector4(a, radius);
                Limb[n++] = new Vector4(b, 0);
            }
            var crown = Vector3.Normalize(j.Head - j.Chest + new Vector3(0, 1e-4f, 0)) * 0.05f;
            Add(j.Head - crown, j.Head + crown, 0.14f);
            Add(j.Hips, j.Chest, 0.17f);
            foreach (var (knee, ankle, elbow, hand) in new[] { j.Left, j.Right })
            {
                Add(ankle, knee, 0.08f);
                Add(knee, j.Hips, 0.1f);
                Add(j.Chest, elbow, 0.06f);
                Add(elbow, hand, 0.06f);
            }
            PlateCount = j.TwoPlates ? 2 : 1;
            Put(0, j.Plate);
            Put(3, j.TwoPlates ? j.Second : default);
            Middle = j.Hips;

            float over = Math.Clamp(Lowest(ground, up) - OnSnow, 0, LingerTo);
            var down = new Vector4(up * (over * linger), 0);
            for (int i = 0; i < Limb.Length; i++) Limb[i] -= down;
            for (int i = 0; i < PlateCount; i++) Plate[i * 3] -= down;
            Middle -= up * (over * linger);
        }

        void Put(int at, (Vector3 Middle, Vector3 Along, Vector3 Across) p)
        {
            Plate[at] = new Vector4(p.Middle, 0);
            Plate[at + 1] = new Vector4(p.Along, 0);
            Plate[at + 2] = new Vector4(p.Across, 0);
        }

        static Vector3 Xyz(Vector4 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>how high his lowest part is over the snow (m)</summary>
        float Lowest(Vector3 ground, Vector3 up)
        {
            float low = float.PositiveInfinity;
            for (int i = 0; i < Limb.Length; i++) low = Math.Min(low, Vector3.Dot(Xyz(Limb[i]) - ground, up) - Limb[i - i % 2].W);
            for (int i = 0; i < PlateCount; i++)
                low = Math.Min(low, Vector3.Dot(Xyz(Plate[i * 3]) - ground, up)
                    - Math.Abs(Vector3.Dot(Xyz(Plate[i * 3 + 1]), up)) - Math.Abs(Vector3.Dot(Xyz(Plate[i * 3 + 2]), up)));
            return low;
        }

        /// <summary>the share of the sky he hides from <paramref name="p"/> on snow facing <paramref name="up"/></summary>
        public float Share(Vector3 p, Vector3 up)
        {
            float t = Math.Clamp((Vector3.Distance(p, Middle) - FadeFrom) / (Reach - FadeFrom), 0, 1);
            if (t >= 1) return 0;
            float board = 0, open = 1;
            Span<float> over = stackalloc float[Plates];
            for (int i = 0; i < PlateCount; i++)
            {
                Vector3 middle = Xyz(Plate[i * 3]), along = Xyz(Plate[i * 3 + 1]), across = Xyz(Plate[i * 3 + 2]);
                over[i] = SkyShade.Over(p, up, middle, along, across);
                board += over[i] * SkyShade.Plate(p, up, middle, along, across);
            }
            for (int i = 0; i < Limbs; i++)
            {
                Vector3 a = Xyz(Limb[i * 2]), b = Xyz(Limb[i * 2 + 1]);
                float radius = Limb[i * 2].W, share = SkyShade.Limb(p, up, a, b, radius), hidden = 0;
                for (int k = 0; k < PlateCount; k++)
                    hidden += over[k] * (Behind(k, p, up, Vector3.Lerp(a, b, 0.25f), radius)
                        + Behind(k, p, up, Vector3.Lerp(a, b, 0.75f), radius)) / 2;
                open *= 1 - share * (1 - Math.Min(1, hidden));
            }
            return (1 - (1 - Math.Min(1, board)) * open) * (1 - t * t * (3 - 2 * t));
        }

        /// <summary>how far plate <paramref name="k"/> stands between <paramref name="p"/> and <paramref name="to"/>, 0 to 1</summary>
        float Behind(int k, Vector3 p, Vector3 up, Vector3 to, float radius)
        {
            Vector3 along = Xyz(Plate[k * 3 + 1]), across = Xyz(Plate[k * 3 + 2]), face = Vector3.Cross(along, across);
            Vector3 middle = Xyz(Plate[k * 3]) - p, way = to - p;
            middle += up * Math.Max(0, SkyShade.Soft - Vector3.Dot(middle, up)); // as far over the snow as SkyShade.Plate has it
            float into = Vector3.Dot(way, face), at = Vector3.Dot(middle, face) / (Math.Abs(into) < 1e-6f ? 1e-6f : into);
            if (at <= 0 || at >= 1) return 0;
            Vector3 hit = way * at - middle;
            float soft = 2 * (Blur * radius * at + 0.001f);
            return Within(hit, along, soft) * Within(hit, across, soft);
        }

        static float Within(Vector3 hit, Vector3 reach, float soft)
        {
            float length = Math.Max(reach.Length(), 1e-4f);
            return Math.Clamp((length - Math.Abs(Vector3.Dot(hit, reach)) / length) / soft + 0.5f, 0, 1);
        }
    }
}
