using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The baked tree kit as one file (Trees/Resources/TreeKit.treekit, imported by the Editor's TreeKitImporter): the
    /// card atlas and its detail map, the impostor atlases, every kit mesh in the TS frame, the impostor half-widths and the
    /// species crown ratios the meshes were built for. Little-endian, a 8-byte header (magic, version), then the body
    /// deflated, so the same kit always writes the same bytes.
    /// </summary>
    public sealed class KitFile
    {
        public const uint Magic = 0x4B544153; // "SATK"
        public const int Version = 3;

        /// <summary>an RGBA32 image and its mip chain, level 0 first, row 0 at the bottom</summary>
        public sealed class Image
        {
            public int Width, Height;
            public bool Srgb;
            public List<byte[]> Mips = new List<byte[]>();
        }

        public Image Atlas, Detail, ImpAlbedo, ImpNormal, ImpSnow;
        /// <summary>[species * variants + variant]</summary>
        public KitMesh[] Lod0, Lod0Mid, Lod1;
        /// <summary>the trees up close, by the same index; null for a species that has none (<see cref="TreeShapes.CloseUp"/>)</summary>
        public KitMesh[] Close;
        /// <summary>by ShrubKit mesh index; null where a young conifer draws a <see cref="Lod1"/> mesh</summary>
        public KitMesh[] Shrubs;
        /// <summary>the impostor frame's half-width per species (crown radii), and the crown ratios the meshes were built at</summary>
        public double[] HalfW, CrownRatio;

        public byte[] Write()
        {
            using var file = new MemoryStream();
            using (var head = new BinaryWriter(file, System.Text.Encoding.UTF8, true)) { head.Write(Magic); head.Write(Version); }
            using (var z = new DeflateStream(file, CompressionLevel.Optimal, true))
            using (var w = new BinaryWriter(z))
            {
                foreach (var img in Images()) WriteImage(w, img);
                foreach (var set in MeshSets()) { w.Write(set.Length); foreach (var m in set) WriteMesh(w, m); }
                WriteDoubles(w, HalfW); WriteDoubles(w, CrownRatio);
            }
            return file.ToArray();
        }

        /// <summary>the kit in bytes; a file cut short, of another version or not a kit throws InvalidDataException</summary>
        public static KitFile Read(byte[] bytes)
        {
            if (bytes.Length < 8 || BitConverter.ToUInt32(bytes, 0) != Magic) throw new InvalidDataException("not a baked tree kit");
            int version = BitConverter.ToInt32(bytes, 4);
            if (version != Version) throw new InvalidDataException($"tree kit version {version}, this game reads {Version}: bake it again");
            try
            {
                using var z = new DeflateStream(new MemoryStream(bytes, 8, bytes.Length - 8), CompressionMode.Decompress);
                using var r = new BinaryReader(z);
                var k = new KitFile
                {
                    Atlas = ReadImage(r), Detail = ReadImage(r), ImpAlbedo = ReadImage(r), ImpNormal = ReadImage(r), ImpSnow = ReadImage(r),
                };
                k.Lod0 = ReadMeshes(r); k.Lod0Mid = ReadMeshes(r); k.Lod1 = ReadMeshes(r); k.Shrubs = ReadMeshes(r);
                k.Close = ReadMeshes(r);
                k.HalfW = ReadDoubles(r); k.CrownRatio = ReadDoubles(r);
                return k;
            }
            catch (EndOfStreamException e) { throw new InvalidDataException("the tree kit file is cut short", e); }
        }

        IEnumerable<Image> Images() => new[] { Atlas, Detail, ImpAlbedo, ImpNormal, ImpSnow };
        IEnumerable<KitMesh[]> MeshSets() => new[] { Lod0, Lod0Mid, Lod1, Shrubs, Close };

        static void WriteImage(BinaryWriter w, Image img)
        {
            w.Write(img.Width); w.Write(img.Height); w.Write(img.Srgb); w.Write(img.Mips.Count);
            foreach (var m in img.Mips) { w.Write(m.Length); w.Write(m); }
        }

        static Image ReadImage(BinaryReader r)
        {
            var img = new Image { Width = r.ReadInt32(), Height = r.ReadInt32(), Srgb = r.ReadBoolean() };
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) img.Mips.Add(Exactly(r, r.ReadInt32()));
            return img;
        }

        static void WriteMesh(BinaryWriter w, KitMesh m)
        {
            w.Write(m != null);
            if (m == null) return;
            foreach (var a in new[] { m.Pos, m.Nor, m.Uv, m.Col, m.Hold, m.Core, m.Root, m.Kind ?? new float[m.VertexCount] })
            {
                w.Write(a.Length);
                foreach (float f in a) w.Write(f);
            }
            w.Write(m.Idx.Length); foreach (int i in m.Idx) w.Write(i);
            w.Write(m.CastCount);
        }

        static KitMesh[] ReadMeshes(BinaryReader r)
        {
            var o = new KitMesh[r.ReadInt32()];
            for (int k = 0; k < o.Length; k++)
            {
                if (!r.ReadBoolean()) continue;
                float[] F() { var a = new float[r.ReadInt32()]; for (int i = 0; i < a.Length; i++) a[i] = r.ReadSingle(); return a; }
                var m = new KitMesh { Pos = F(), Nor = F(), Uv = F(), Col = F(), Hold = F(), Core = F(), Root = F(), Kind = F() };
                m.Idx = new int[r.ReadInt32()];
                for (int i = 0; i < m.Idx.Length; i++) m.Idx[i] = r.ReadInt32();
                m.CastCount = r.ReadInt32();
                o[k] = m;
            }
            return o;
        }

        static void WriteDoubles(BinaryWriter w, double[] a) { w.Write(a.Length); foreach (double d in a) w.Write(d); }

        static double[] ReadDoubles(BinaryReader r)
        {
            var a = new double[r.ReadInt32()];
            for (int i = 0; i < a.Length; i++) a[i] = r.ReadDouble();
            return a;
        }

        static byte[] Exactly(BinaryReader r, int n)
        {
            var b = r.ReadBytes(n);
            if (b.Length != n) throw new EndOfStreamException();
            return b;
        }
    }
}
