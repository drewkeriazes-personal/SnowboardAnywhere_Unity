using System;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// The engine-free vertex has the bytes Unity's Vector3, Color32, Vector2 and Vector4 gave it, so the vertex buffer
    /// and ChunkMesh.Layout read it as before (Unity's TerrainVertexLayoutTests checks Layout against the struct).
    /// </summary>
    public sealed class VertexLayoutTests
    {
        static readonly (string field, int offset)[] Old =
        {
            ("Pos", 0), ("Normal", 12), ("Mask", 24), ("Uv", 28), ("Lod", 36), ("Mogul", 48), ("MogLine", 64), ("Track", 68),
            ("Exposure", 72), ("Lift", 76),
        };

        [Test]
        public void TheVertexIsTheOldLayout()
        {
            Assert.AreEqual(80, Marshal.SizeOf<TerrainVertex>(), "stride");
            foreach (var (field, offset) in Old)
                Assert.AreEqual(offset, (int)Marshal.OffsetOf<TerrainVertex>(field), field);
            Assert.AreEqual(Old.Length, typeof(TerrainVertex).GetFields().Length, "no field added or dropped");
        }

        [Test]
        public void AFilledVertexIsTheOldBytes()
        {
            var v = new TerrainVertex
            {
                Pos = new Float3(1.5f, -2, 3), Normal = new Float3(0.25f, 0.5f, -0.75f), Mask = new Rgba32(1, 2, 3, 4),
                Uv = new Float2(0.125f, 0.875f), Lod = new Float3(13, 2, 1), Mogul = new Float4(0.5f, 2.25f, -0.3f, 0.4f),
                MogLine = 0.6f, Track = new Snorm8x4 { X = -127, Y = 5, Z = 127, W = 0 }, Exposure = new Rgba32(250, 9, 0, 0),
                Lift = 7.5f,
            };
            var want = new byte[80];
            void F(int at, params float[] fs) { for (int i = 0; i < fs.Length; i++) BitConverter.GetBytes(fs[i]).CopyTo(want, at + 4 * i); }
            void B(int at, params byte[] bs) => bs.CopyTo(want, at);
            F(0, 1.5f, -2, 3); F(12, 0.25f, 0.5f, -0.75f); B(24, 1, 2, 3, 4); F(28, 0.125f, 0.875f); F(36, 13, 2, 1);
            F(48, 0.5f, 2.25f, -0.3f, 0.4f); F(64, 0.6f); B(68, unchecked((byte)-127), 5, 127, 0); B(72, 250, 9, 0, 0); F(76, 7.5f);
            CollectionAssert.AreEqual(want, MemoryMarshal.AsBytes(new[] { v }.AsSpan()).ToArray());
        }
    }
}
