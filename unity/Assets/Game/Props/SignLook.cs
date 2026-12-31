using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>puts a sign's <see cref="SignPrint"/> on its boards, in the levels it can be read from</summary>
    static class SignLook
    {
        static SignFont _font;
        public static SignFont Font => _font ??= SignFont.Parse(Resources.Load<TextAsset>("SignFont").text);

        /// <summary>
        /// the lettering in each level that has a print (null: none), all of them one mesh, which is returned for its owner to
        /// free; `both`: on the back too, turned half round
        /// </summary>
        public static Mesh Letter(GameObject sign, IReadOnlyList<MeshRenderer> drawn, IReadOnlyList<SignPrint> prints, string name, bool both = false)
        {
            var mesh = ToMesh(prints[0], name);
            Letter(sign, drawn, prints, mesh, both);
            return mesh;
        }

        /// <summary>the same with a mesh several signs share</summary>
        public static void Letter(GameObject sign, IReadOnlyList<MeshRenderer> drawn, IReadOnlyList<SignPrint> prints, Mesh mesh,
            bool both = false)
        {
            var ink = Resources.Load<Material>("SignPrint");
            var group = sign.GetComponent<LODGroup>();
            var lods = group.GetLODs();
            for (int i = 0; i < lods.Length; i++)
            {
                if (prints[i] == null) continue;
                var all = new List<Renderer> { drawn[i] };
                for (int side = 0; side < (both ? 2 : 1); side++)
                {
                    var part = PropMaterial.Part(drawn[i].transform, "print", mesh, false, ink);
                    part.transform.localRotation = Quaternion.Euler(0, 180 * side, 0);
                    all.Add(part.GetComponent<MeshRenderer>());
                }
                lods[i].renderers = all.ToArray();
            }
            group.SetLODs(lods);
        }

        public static Mesh ToMesh(SignPrint print, string name)
        {
            var mesh = new Mesh
            {
                name = name, vertices = print.Pos.Select(p => p.ToVector3()).ToArray(),
                normals = Enumerable.Repeat(Vector3.back, print.Pos.Count).ToArray(),
                uv = print.Uv.Select(p => new Vector2(p.u, p.v)).ToArray(),
                colors = print.Col.Select(c => new Color(c.r, c.g, c.b)).ToArray(),
            };
            mesh.SetTriangles(print.Tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
