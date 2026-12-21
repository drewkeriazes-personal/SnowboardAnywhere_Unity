using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// The line's gondola cabin can be seen into, so the riders seated in it show: level rays through its window band,
    /// along the line and across it, meet none of its triangles (its glass is a mesh of its own, drawn see-through), while
    /// the same rays below the sill meet its lower body
    /// </summary>
    public sealed class LiftCabinTests
    {
        [Test]
        public void GondolaWindowsAreSeeThrough()
        {
            Mesh mesh = LiftModels.Gondola(), glass = LiftModels.CabinGlass();
            try
            {
                float window = (LiftModels.Cabin.SillY + LiftModels.Cabin.HeadY) / 2, low = LiftModels.Cabin.SillY - 0.5f;
                foreach (float off in new[] { -0.5f, 0, 0.5f })
                {
                    Assert.False(Hits(mesh, new Vector3(off, window, -5), Vector3.forward), $"along the line at x {off}");
                    Assert.False(Hits(mesh, new Vector3(-5, window, off), Vector3.right), $"across the line at z {off}");
                    Assert.True(Hits(mesh, new Vector3(off, low, -5), Vector3.forward), "the lower body is solid");
                }
                Assert.That(glass.bounds.max.y, Is.EqualTo(LiftModels.Cabin.HeadY).Within(0.05f), "the glass fills the band");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(glass);
            }
        }

        /// <summary>whether the ray meets any of the mesh's triangles (Moller-Trumbore)</summary>
        static bool Hits(Mesh mesh, Vector3 from, Vector3 dir)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], e1 = v[t[i + 1]] - a, e2 = v[t[i + 2]] - a, p = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-8f) continue;
                Vector3 s = from - a;
                float u = Vector3.Dot(s, p) / det;
                if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(dir, q) / det;
                if (w < 0 || u + w > 1) continue;
                if (Vector3.Dot(e2, q) / det > 0) return true;
            }
            return false;
        }
    }
}
