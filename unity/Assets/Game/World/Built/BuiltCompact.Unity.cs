using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// A built mesh in 36 bytes a vertex, for ones with a whole village in them: byte normals and colours, and the walls'
    /// windows (<see cref="Facade"/>) as half floats. BuiltLook.ToMesh is for single pieces, which are smooth and small.
    /// </summary>
    public static class BuiltCompact
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Vertex
        {
            public Vector3 Position;
            public sbyte Nx, Ny, Nz, Pad;
            public Color32 Color;
            public Vector2 Uv;
            public ushort Bay, High, Code, Ends;
        }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
        };

        const MeshUpdateFlags AsGiven = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

        public static Mesh ToMesh(BuiltMesh m, string name)
        {
            int n = m.Pos.Count;
            var v = new Vertex[n];
            var box = n > 0 ? new Bounds(m.Pos[0].ToVector3(), Vector3.zero) : default;
            for (int i = 0; i < n; i++)
            {
                var (p, q, c) = (m.Pos[i].ToVector3(), m.Nrm[i], m.Col[i]);
                var w = i < m.Walls.Count ? m.Walls[i] : default;
                box.Encapsulate(p);
                v[i] = new Vertex
                {
                    Position = p, Nx = Signed(q.X), Ny = Signed(q.Y), Nz = Signed(q.Z), Color = new Color(c.r, c.g, c.b, c.a),
                    Uv = new Vector2(m.Uv[i].u, m.Uv[i].v), Bay = Mathf.FloatToHalf((float)w.Bay), High = Mathf.FloatToHalf((float)w.High),
                    Code = Mathf.FloatToHalf(w.Bay > 0 ? w.Code : 0), Ends = Mathf.FloatToHalf(w.Bay > 0 ? w.Ends : 0),
                };
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertexBufferParams(n, Layout);
            mesh.SetVertexBufferData(v, 0, 0, n, 0, AsGiven);
            mesh.SetIndexBufferParams(m.Tri.Count, IndexFormat.UInt32);
            mesh.SetIndexBufferData(m.Tri, 0, 0, m.Tri.Count, AsGiven);
            mesh.bounds = box;
            Draw(mesh, m.Tri.Count);
            return mesh;
        }

        /// <summary>draw only the first `indices` of a mesh made here</summary>
        public static void Draw(Mesh mesh, int indices)
        {
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices) { bounds = mesh.bounds, vertexCount = mesh.vertexCount }, AsGiven);
        }

        /// <summary>the same, from `split` on as a second part with a material of its own</summary>
        public static void Draw(Mesh mesh, int split, int indices)
        {
            Draw(mesh, split);
            mesh.subMeshCount = 2;
            var rest = new SubMeshDescriptor(split, indices - split) { bounds = mesh.bounds, vertexCount = mesh.vertexCount };
            mesh.SetSubMesh(1, rest, AsGiven);
        }

        static sbyte Signed(float x) => (sbyte)Mathf.RoundToInt(Mathf.Clamp(x, -1, 1) * 127);
    }
}
