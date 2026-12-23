using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Buildings.Tests
{
    /// <summary>the shared surfaces as Unity loads them, and the -heroes building drawn, waiting and freed as a cell is</summary>
    public sealed class HeroBuildingTests
    {
        static Buildings Make(bool heroes, System.Func<double, double, double, double, bool> ready = null)
        {
            var f = new Features();
            f.Buildings.Add(new BuildingFeature
            {
                Name = BuildingMesh.Hero, Kind = "commercial", ZBase = 100, ZMax = 101, Height = 9.6,
                Points = new[] { new[] { 10.0, 10 }, new[] { 47.0, 10 }, new[] { 47.0, 28 }, new[] { 10.0, 28 } },
            });
            var b = new GameObject("hero check").AddComponent<Buildings>();
            b.heroes = heroes;
            b.GroundReady = ready;
            b.Build(f);
            return b;
        }

        static MeshRenderer[] Drawn(Buildings b) => b.GetComponentsInChildren<MeshRenderer>().Where(r =>
            r.name.StartsWith(BuildingMesh.Hero)).ToArray();

        /// <summary>a missing or wrongly imported texture logs an error, which fails the test by itself</summary>
        [Test]
        public void EverySurfaceIsInTheSharedArrays()
        {
            Assert.IsNotNull(BuiltLook.Material);
            Assert.IsTrue(BuiltLook.Material.enableInstancing, "the chairs draw instanced");
            foreach (string id in new[] { "_SA_BuiltAlbedo", "_SA_BuiltNormal" })
                Assert.AreEqual(BuiltSurfaces.Textures.Length, ((Texture2DArray)Shader.GetGlobalTexture(id)).depth, id);
            var looks = Shader.GetGlobalVectorArray("_SA_BuiltLook");
            for (int i = 0; i < BuiltSurfaces.Textures.Length; i++) Assert.Greater(looks[i].x, 0, BuiltSurfaces.Textures[i]
                + " is drawn plain");
        }

        [Test]
        public void OffDrawsNoHero()
        {
            var b = Make(false);
            try { Assert.IsEmpty(Drawn(b)); }
            finally { Object.DestroyImmediate(b.gameObject); }
        }

        [Test]
        public void TheHeroWaitsForItsGroundAndItsMeshIsFreed()
        {
            var b = Make(true, (x0, y0, x1, y1) => false);
            var drawn = Drawn(b);
            Assert.AreEqual(BuiltDetail.Levels, drawn.Length);
            var meshes = drawn.Select(r => r.GetComponent<MeshFilter>().sharedMesh).ToArray();
            foreach (var r in drawn)
            {
                Assert.IsFalse(r.enabled, "hidden until the ground under it is real");
                Assert.AreSame(BuiltLook.Material, r.sharedMaterial);
                Assert.AreEqual(WorldFrame.ToUnity(10, 10, 101), r.transform.position);
            }
            // edit mode sends a component that never woke no OnDestroy
            typeof(Buildings).GetMethod("OnDestroy", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(b, null);
            Object.DestroyImmediate(b.gameObject);
            Assert.IsTrue(meshes.All(m => m == null), "its meshes go with it");
        }

        /// <summary>the switch is by size on screen, whatever bias the quality level puts on it</summary>
        [Test]
        public void ItsLevelsSwitchWhereAPixelHidesTheChange()
        {
            var b = Make(true);
            try
            {
                var group = b.GetComponentInChildren<LODGroup>();
                var lods = group.GetLODs();
                Assert.AreEqual(LODFadeMode.CrossFade, group.fadeMode);
                Assert.AreEqual(BuiltDetail.Levels, lods.Length);
                for (int i = 1; i < lods.Length; i++)
                    Assert.AreEqual(BuiltDetail.Share(i, group.size) * QualitySettings.lodBias,
                        lods[i - 1].screenRelativeTransitionHeight, 1e-3);
                Assert.AreEqual(0, lods[lods.Length - 1].screenRelativeTransitionHeight, "never culled");
            }
            finally { Object.DestroyImmediate(b.gameObject); }
        }
    }
}
