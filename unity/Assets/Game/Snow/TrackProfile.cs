using System;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// A track's cross-section: <see cref="P"/> vertices across the travel direction, a pressed floor, steep walls and a
    /// feathered lip each side, and how a committed carve collapses it into a knife cut. Pack and Unity agree on it: the
    /// offsets are along the section's across vector, the heights in units of its depth.
    /// </summary>
    public static class TrackProfile
    {
        /// <summary>m: a knife cut is about 1 cm wide</summary>
        public const float MinHalf = 0.005f;
        /// <summary>m: how far out a committed carve's base slants up to the snow</summary>
        public const float Slant = 0.06f;

        /// <summary>per vertex: across offset sx * half + dx (m), height in units of the depth, alpha</summary>
        public static readonly (float Sx, float Dx, float H, float A)[] Vertices =
        {
            (-1, -0.09f, 0, 0),         // outer edge, blends into the snow
            (-1, -0.04f, 0.35f, 0.45f), // berm lip (feathered)
            (-1, 0, 0.15f, 1),          // wall top
            (-1, 0.025f, -1, 1),        // floor edge
            (1, -0.025f, -1, 1),
            (1, 0, 0.15f, 1),
            (1, 0.04f, 0.35f, 0.45f),
            (1, 0.09f, 0, 0),
        };
        public static readonly int P = Vertices.Length;

        /// <summary>
        /// m off the centre line: the snow a track works over, however thin its cut, in full out to the first and none by
        /// the second. About a board's width, and wide enough for the deformation target's 12 to 19 cm texels to hold
        /// </summary>
        public const float WorkedFull = 0.15f, WorkedNone = 0.3f;

        /// <summary>
        /// how far out (m) vertex k is pushed in the deformation target so it covers the snow the track worked. Only the
        /// lips and the outer edge move: they stand at or over the snow, so the depression keeps its width
        /// </summary>
        public static float WorkedReach(int k, float offset)
        {
            var v = Vertices[k];
            float reach = v.A == 0 ? WorkedNone : v.A < 1 ? WorkedFull : 0;
            return Math.Max(0, reach - Math.Abs(offset));
        }

        /// <summary>how far the lips spread for a berm of 0..1</summary>
        public static float Lip(float berm) => 1 + 2.5f * berm;

        /// <summary>0..1 how far the groove has collapsed from a trench into the knife cut of a committed carve</summary>
        public static float EdgeCurve(float edge)
        {
            float t = (edge - 0.15f) / 0.65f;
            if (t < 0) t = 0;
            else if (t > 1) t = 1;
            return t * t * (3 - 2 * t);
        }

        /// <summary>+ the engaged side of a tilted section, - the disengaged side, scaled by how far it has collapsed</summary>
        public static float SideMorph(float side, float tilt) => side * Math.Sign(tilt) * EdgeCurve(Math.Abs(tilt));

        /// <summary>
        /// the most (m) the snow stands over a straight ribbon between two sections' centres; 0 where it dips under it or has
        /// no height. <paramref name="snow"/> gives the height at a level (x, z)
        /// </summary>
        public static float Bulge(Func<float, float, float> snow, (float X, float Y, float Z) a, (float X, float Y, float Z) b)
        {
            float most = 0;
            for (int i = 1; i < 4; i++)
            {
                float t = i / 4f, over = snow(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t) - (a.Y + (b.Y - a.Y) * t);
                if (over > most) most = over;
            }
            return most;
        }

        /// <summary>across offset of vertex k: the floor inset shrinks with the width, the base side slides out along the slant</summary>
        public static float Offset(int k, float half, float lipWidth, float tilt)
        {
            var v = Vertices[k];
            if (v.H < 0) return v.Sx * Math.Max(0, half - Math.Min(0.025f, 0.45f * half));
            float dis = Math.Max(0, -SideMorph(v.Sx, tilt));
            return v.Sx * (half + dis * Slant) + v.Dx * (Math.Abs(v.Dx) > 0.03f ? lipWidth : 1);
        }
    }
}
