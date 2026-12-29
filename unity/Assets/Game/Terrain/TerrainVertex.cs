using System;
using System.Runtime.InteropServices;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// One terrain vertex as the GPU sees it (ChunkMesh.Layout). The shader reads: the normal (central differences of the
    /// chunk's heights), the pack mask (R rock, G scree, B groomed, A canopy; zero on chunks coarser than 8 m), the chunk
    /// UV (0..1 across the chunk, south-west corner 0) and lod = (level, grid spacing in metres, 1 on skirt vertices, 0
    /// elsewhere). The world position comes from the object transform; pack x, y = world x, z plus the global
    /// _TerrainPackOrigin. Mogul: the mogul field's inputs (<see cref="TerrainMoguls.Vertex"/>: raw amplitude, draw path,
    /// downhill vector) and MogLine its tree line weight, zero on chunks coarser than 16 m. Track: the old tracks' travel
    /// direction (pack east, north; length the coherence) and density (<see cref="TerrainTracks"/>), zero on chunks coarser
    /// than 4 m; its fourth byte, on
    /// every chunk, how much of a cliff the ground is (<see cref="TerrainExposure"/>). Exposure: the ridge scour (R, before its forest gate) and the talus apron (G, zero on chunks coarser than
    /// 8 m), <see cref="TerrainExposure"/>; zero where the build has none; B and A the slope of a groomed run's afternoon bumps
    /// (<see cref="TerrainMoguls.SoftSlope"/>). Lift: how far the shader raises forested ground
    /// by its canopy past the drawn trees (m, <see cref="TerrainLift"/>), zero on chunks with the mask.
    ///
    /// Plain structs with the byte layout Unity's Vector3, Color32, Vector2 and Vector4 gave it (80 bytes), so the
    /// vertices build without the engine and still go to SetVertexBufferData as they are; TerrainVertex.Unity.cs converts.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TerrainVertex
    {
        public Float3 Pos, Normal;
        public Rgba32 Mask;
        public Float2 Uv;
        public Float3 Lod;
        public Float4 Mogul;
        public float MogLine;
        public Snorm8x4 Track;
        public Rgba32 Exposure;
        public float Lift;
    }

    [StructLayout(LayoutKind.Sequential)]
    public partial struct Float2
    {
        public float X, Y;
        public Float2(float x, float y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public partial struct Float3
    {
        public float X, Y, Z;
        public Float3(float x, float y, float z) { X = x; Y = y; Z = z; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public partial struct Float4
    {
        public float X, Y, Z, W;
        public Float4(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }
    }

    /// <summary>four bytes the GPU reads as 0..1 (VertexAttributeFormat.UNorm8)</summary>
    [StructLayout(LayoutKind.Sequential)]
    public partial struct Rgba32
    {
        public byte R, G, B, A;
        public Rgba32(byte r, byte g, byte b, byte a) { R = r; G = g; B = b; A = a; }
    }

    /// <summary>four signed bytes the GPU reads as -1..1 (VertexAttributeFormat.SNorm8); zero is exact</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Snorm8x4
    {
        public sbyte X, Y, Z, W;

        public static Snorm8x4 From(Float3 v, float w = 0) => new Snorm8x4 { X = B(v.X), Y = B(v.Y), Z = B(v.Z), W = B(w) };

        static sbyte B(float f) => (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, f)) * 127);

        public Float3 ToFloat3() => new Float3(X / 127f, Y / 127f, Z / 127f);
    }
}
