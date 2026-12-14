using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The vertex buffer layout the GPU reads (ChunkMesh.Layout) walks <see cref="TerrainVertex"/>'s fields in order, at
    /// their offsets, and the plain structs are as big as the Unity types they stand for. dotnet's VertexLayoutTests pins
    /// the struct's bytes; this pins the attributes to them.
    /// </summary>
    public sealed class TerrainVertexLayoutTests
    {
        static readonly string[] Fields = { "Pos", "Normal", "Mask", "Uv", "Lod", "Mogul", "MogLine", "Track", "Exposure", "Lift" };

        [Test]
        public void TheLayoutMatchesTheStruct()
        {
            var layout = ChunkMesh.Layout;
            Assert.AreEqual(Fields.Length, layout.Length, "one attribute per field");
            int offset = 0;
            for (int i = 0; i < layout.Length; i++)
            {
                Assert.AreEqual(0, layout[i].stream, "one stream");
                Assert.AreEqual(offset, (int)Marshal.OffsetOf<TerrainVertex>(Fields[i]), $"{layout[i].attribute} is {Fields[i]}");
                int size = layout[i].format == VertexAttributeFormat.Float32 ? 4 : 1;
                Assert.AreEqual(Marshal.SizeOf(typeof(TerrainVertex).GetField(Fields[i]).FieldType), size * layout[i].dimension,
                    $"{Fields[i]}'s size");
                offset += size * layout[i].dimension;
            }
            Assert.AreEqual(offset, Marshal.SizeOf<TerrainVertex>(), "stride");
        }

        [Test]
        public void ThePlainStructsAreTheUnityTypesSizes()
        {
            Assert.AreEqual(Marshal.SizeOf<Vector2>(), Marshal.SizeOf<Float2>());
            Assert.AreEqual(Marshal.SizeOf<Vector3>(), Marshal.SizeOf<Float3>());
            Assert.AreEqual(Marshal.SizeOf<Vector4>(), Marshal.SizeOf<Float4>());
            Assert.AreEqual(Marshal.SizeOf<Color32>(), Marshal.SizeOf<Rgba32>());
            Color32 c = new Rgba32(1, 2, 3, 4);
            Assert.AreEqual(new byte[] { 1, 2, 3, 4 }, new[] { c.r, c.g, c.b, c.a }, "the bytes keep their channels");
        }
    }
}
