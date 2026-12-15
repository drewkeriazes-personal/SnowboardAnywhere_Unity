using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;

namespace SnowboardAnywhere.Game.People.Tests
{
    /// <summary>
    /// FEAT-596: the baked people inherit the rider's default fit (baggy, the flared hem) and its colour stream, and still
    /// bake: a skier and a sitter each come out as one mesh with triangles in every outfit colour
    /// </summary>
    public sealed class PeopleBakeFitTests
    {
        [Test]
        public void BakesWithTheDefaultFit()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            var outfit = new Outfit { name = "Classic red", jacket = "#ef4444", pants = "#1f2937", helmet = "#111111", board = "#1d4ed8", gloves = "#111111" };
            try
            {
                bake.Skier(Matrix4x4.identity, outfit, 0.2f, 1, 0);
                var skier = bake.Take("skier", out var skierMats);
                bake.Sitter(Matrix4x4.identity, outfit, 0.2f);
                var sitter = bake.Take("sitter", out var sitterMats);
                foreach (var (m, mats) in new[] { (skier, skierMats), (sitter, sitterMats) })
                {
                    Assert.Greater(m.vertexCount, 1000, m.name);
                    Assert.AreEqual(mats.Length, m.subMeshCount, m.name);
                    for (int i = 0; i < m.subMeshCount; i++) Assert.Greater(m.GetTriangles(i).Length, 0, $"{m.name} {mats[i].name}");
                    Object.DestroyImmediate(m);
                }
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>a modelled round bakes from its far mesh (Rider_LOD1) where it has one, the full body where not (v1)</summary>
        [Test]
        public void BakesTheModelsFarMesh()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            var outfit = new Outfit { jacket = "#ff0000", pants = "#00ff00", helmet = "#0000ff", board = "#ffffff", gloves = "#000000" };
            int Tris(RiderModel m)
            {
                bake.Model = m;
                bake.Sitter(Matrix4x4.identity, outfit, 0.3f);
                var mesh = bake.Take("check", out _);
                int n = mesh.triangles.Length / 3;
                Object.DestroyImmediate(mesh);
                return n;
            }
            try
            {
                int v1 = Tris(RiderModel.V1), v3 = Tris(RiderModel.V3);
                Assert.Greater(v1, 12000, "v1 has no LOD1: the full body");
                Assert.Less(v3, 5500, "v3: LOD1 (about 2.8k), its two bindings (762 each) and the deck");
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }
    }
}
