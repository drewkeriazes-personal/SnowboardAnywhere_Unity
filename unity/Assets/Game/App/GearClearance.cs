using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// How near a camera's path comes to anything in the gear room, for its stills and its test: every triangle that stands, and
    /// the people as balls along their bones.
    /// </summary>
    public sealed class GearClearance
    {
        /// <summary>m round a bone: clothes and fur, and a head with what is on it</summary>
        const float Limb = 0.10f, Head = 0.17f;

        readonly List<(Vector3 a, Vector3 b, Vector3 c, string of)> _faces = new List<(Vector3, Vector3, Vector3, string)>();
        readonly List<(Vector3 at, float r, string of)> _balls = new List<(Vector3, float, string)>();

        /// <summary>the room as it stands now, in its own metres</summary>
        public GearClearance(Transform room)
        {
            foreach (var f in room.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = f.sharedMesh;
                // the lit air under the lamp is nothing to run into
                if (mesh == null || !mesh.isReadable || mesh.name == "lamp beam") continue;
                var to = room.worldToLocalMatrix * f.transform.localToWorldMatrix;
                var at = System.Array.ConvertAll(mesh.vertices, v => to.MultiplyPoint3x4(v));
                var tri = mesh.triangles;
                for (int i = 0; i < tri.Length; i += 3) _faces.Add((at[tri[i]], at[tri[i + 1]], at[tri[i + 2]], f.name));
            }
            var seen = new HashSet<Transform>();
            foreach (var s in room.GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (var bone in s.bones)
                {
                    if (bone == null || !seen.Add(bone)) continue;
                    var at = room.InverseTransformPoint(bone.position);
                    _balls.Add((at, bone.name.Contains("Head") ? Head : Limb, bone.name));
                    if (bone.parent == null || !seen.Contains(bone.parent)) continue;
                    var from = room.InverseTransformPoint(bone.parent.position);
                    for (int k = 1; k < 4; k++) _balls.Add((Vector3.Lerp(from, at, k / 4f), Limb, bone.name));
                }
        }

        /// <summary>the nearest a path comes to anything (m), and to what</summary>
        public (float M, string Of) Nearest(IEnumerable<CameraView> path)
        {
            (float M, string Of) least = (float.MaxValue, "");
            foreach (var v in path)
            {
                var near = At(new Vector3(v.EyeX, v.EyeY, v.EyeZ));
                if (near.M < least.M) least = near;
            }
            return least;
        }

        /// <summary>m from an eye to the nearest thing (0 or less in a person), and its name</summary>
        (float M, string Of) At(Vector3 eye)
        {
            (float M, string Of) near = (float.MaxValue, "");
            foreach (var (at, r, of) in _balls)
            {
                float d = Vector3.Distance(eye, at) - r;
                if (d < near.M) near = (d, of);
            }
            float sqr = near.M > 0 ? near.M * near.M : 0;
            foreach (var (a, b, c, of) in _faces)
            {
                float d = (Nearest(eye, a, b, c) - eye).sqrMagnitude;
                if (d < sqr) (sqr, near) = (d, (Mathf.Sqrt(d), of));
            }
            return near;
        }

        /// <summary>the nearest point of a triangle (Ericson, Real-Time Collision Detection, 5.1.5)</summary>
        static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + d1 / (d1 - d3) * ab;
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + d2 / (d2 - d6) * ac;
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (d4 - d3) / (d4 - d3 + d5 - d6) * (c - b);
            float denom = 1 / (va + vb + vc);
            return a + vb * denom * ab + vc * denom * ac;
        }
    }
}
