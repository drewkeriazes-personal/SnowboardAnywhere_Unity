using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    // The vertex structs as Unity's own types, both ways: the same floats and bytes, so nothing rounds.

    public partial struct Float2
    {
        public static implicit operator Vector2(Float2 v) => new Vector2(v.X, v.Y);
        public static implicit operator Float2(Vector2 v) => new Float2(v.x, v.y);
    }

    public partial struct Float3
    {
        public static implicit operator Vector3(Float3 v) => new Vector3(v.X, v.Y, v.Z);
        public static implicit operator Float3(Vector3 v) => new Float3(v.x, v.y, v.z);
    }

    public partial struct Float4
    {
        public static implicit operator Vector4(Float4 v) => new Vector4(v.X, v.Y, v.Z, v.W);
        public static implicit operator Float4(Vector4 v) => new Float4(v.x, v.y, v.z, v.w);
    }

    public partial struct Rgba32
    {
        public static implicit operator Color32(Rgba32 c) => new Color32(c.R, c.G, c.B, c.A);
        public static implicit operator Rgba32(Color32 c) => new Rgba32(c.r, c.g, c.b, c.a);
    }
}
