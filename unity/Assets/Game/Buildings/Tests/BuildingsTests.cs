using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Buildings.Tests
{
    /// <summary>the shared surfaces as Unity loads them, and the buildings drawn, waiting for ground, on Low and freed</summary>
    public sealed class BuildingsTests
    {
        static readonly Vector3 Beside = WorldFrame.ToUnity(28, 5, 103);

        static Buildings Make(System.Func<double, double, double, double, bool> ready = null)
        {
            var f = new Features();
            f.Buildings.Add(new BuildingFeature
            {
                Name = "a hotel", Kind = "hotel", ZBase = 100, ZMax = 101, Height = 9.6,
                Points = new[] { new[] { 10.0, 10 }, new[] { 47.0, 10 }, new[] { 47.0, 28 }, new[] { 10.0, 28 } },
            });
            var b = new GameObject("buildings check").AddComponent<Buildings>();
            b.GroundReady = ready;
            b.Build(f, "vail");
            return b;
        }

        static MeshRenderer[] Drawn(Buildings b, string name) => b.GetComponentsInChildren<MeshRenderer>().Where(r =>
            r.name.StartsWith(name)).ToArray();

        static Mesh MeshOf(MeshRenderer r) => r.GetComponent<MeshFilter>().sharedMesh;

        /// <summary>edit mode sends a component that never woke no OnDestroy</summary>
        static void End(Buildings b)
        {
            typeof(Buildings).GetMethod("OnDestroy", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(b, null);
            Object.DestroyImmediate(b.gameObject);
        }

        /// <summary>the shader reads a wall's windows from every mesh, and one that has no such data is not given zeros</summary>
        [Test]
        public void APieceOnItsOwnSaysItHasNoWindows()
        {
            var piece = new BuiltMesh();
            piece.Box(default, new Float3(1, 0, 0), new Float3(0, 1, 0), new Float3(0, 0, 1), Coat.Of(Surface.Enamel, "#808080"));
            var mesh = BuiltLook.ToMesh(piece, "a box");
            Assert.IsTrue(mesh.HasVertexAttribute(VertexAttribute.TexCoord1));
            Assert.IsTrue(mesh.uv2.All(w => w == Vector2.zero));
            Object.DestroyImmediate(mesh);
        }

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
            var paints = Shader.GetGlobalVectorArray("_SA_FacadePaint");
            for (int i = 0; i < 3 * Facade.Paints.Length; i++) Assert.Greater(paints[i].x, 0, $"paint {i} is black");
        }

        [Test]
        public void EverythingWaitsForItsGroundAndIsFreed()
        {
            var b = Make((x0, y0, x1, y1) => false);
            b.Settle(Beside);
            var drawn = Drawn(b, "");
            Assert.AreEqual(2, drawn.Length, "a cell and its woodwork");
            var meshes = drawn.Select(MeshOf).ToArray();
            var material = drawn[0].sharedMaterial;
            foreach (var r in drawn) Assert.IsFalse(r.enabled, "hidden until the ground under it is real");
            End(b);
            Assert.IsTrue(meshes.All(m => m == null), "its meshes go with it");
            Assert.IsTrue(material == null, "its material goes with it");
            Assert.IsNotNull(BuiltLook.Material, "the shared one stays");
        }

        /// <summary>the compact vertices put a wall where its plan has it, windows and all</summary>
        [Test]
        public void TheCellsMeshStandsOnItsFootprint()
        {
            var b = Make();
            try
            {
                var r = Drawn(b, "buildings")[0];
                var mesh = MeshOf(r);
                var foot = WorldFrame.ToUnity(10, 10, 97.5);
                Assert.IsTrue(mesh.vertices.Any(v => (r.transform.TransformPoint(v) - foot).magnitude < 0.01f), "its first corner's foot");
                Assert.AreEqual(mesh.vertexCount, mesh.uv2.Length);
                Assert.IsTrue(mesh.uv2.Any(w => w.x > 2 && w.y > 2), "its windows' grid");
                Assert.IsTrue(mesh.normals.All(n => Mathf.Abs(n.magnitude - 1) < 0.02f));
                Assert.AreEqual(ShadowCastingMode.On, r.shadowCastingMode);
            }
            finally { End(b); }
        }

        [Test]
        public void TheWoodworkFadesInNearTheCameraAndGoesFarOff()
        {
            var b = Make();
            try
            {
                Assert.IsEmpty(Drawn(b, "woodwork"));
                b.Settle(Beside);
                var near = Drawn(b, "woodwork");
                Assert.AreEqual(1, near.Length);
                Assert.AreEqual(ShadowCastingMode.Off, near[0].shadowCastingMode);
                var group = near[0].GetComponent<LODGroup>();
                Assert.AreEqual(LODFadeMode.CrossFade, group.fadeMode);
                Assert.Greater(group.GetLODs()[0].fadeTransitionWidth, 0);
                b.Settle(Beside);
                Assert.AreEqual(1, Drawn(b, "woodwork").Length, "not twice");
                b.Settle(Beside + new Vector3(2000, 0, 0));
                Assert.IsEmpty(Drawn(b, "woodwork"));
            }
            finally { End(b); }
        }

        /// <summary>the gaps between a railing's boards need a discard, so only railings close by have it</summary>
        [Test]
        public void OnlyRailingsCloseByDrawWithGaps()
        {
            var b = Make();
            try
            {
                var r = Drawn(b, "buildings")[0];
                var mesh = MeshOf(r);
                long all = mesh.GetIndexCount(0);
                void Closed(string when)
                {
                    Assert.AreEqual(1, mesh.subMeshCount, when);
                    Assert.AreEqual(all, mesh.GetIndexCount(0), when);
                    Assert.IsTrue(r.sharedMaterials.Single().IsKeywordEnabled("_BUILT_WHOLE"), when);
                }
                Closed("before any camera");
                b.Follow(Beside);
                Assert.AreEqual(2, mesh.subMeshCount);
                Assert.AreEqual(all, mesh.GetIndexCount(0) + mesh.GetIndexCount(1), "every triangle once");
                var boards = mesh.GetIndices(1);
                Assert.IsNotEmpty(boards);
                var walls = new System.Collections.Generic.List<Vector4>();
                mesh.GetUVs(1, walls);
                Assert.IsTrue(boards.All(i => (int)walls[i].z % 16 == (int)FacadeKind.Railing), "only railings");
                Assert.IsFalse(r.sharedMaterials[1].IsKeywordEnabled("_BUILT_WHOLE"));
                b.Follow(Beside + new Vector3(2000, 0, 0));
                Closed("far off");
            }
            finally { End(b); }
        }

        [Test]
        public void LowDrawsNeitherWoodworkNorBalconies()
        {
            var b = Make();
            try
            {
                b.Settle(Beside);
                var cell = MeshOf(Drawn(b, "buildings")[0]);
                long all = cell.GetIndexCount(0);
                b.Detailed = false;
                Assert.IsEmpty(Drawn(b, "woodwork"));
                Assert.Less(cell.GetIndexCount(0), all);
                b.Settle(Beside);
                Assert.IsEmpty(Drawn(b, "woodwork"), "none is built on Low");
                b.Detailed = true;
                b.Settle(Beside);
                Assert.AreEqual(all, cell.GetIndexCount(0));
                Assert.AreEqual(1, Drawn(b, "woodwork").Length);
            }
            finally { End(b); }
        }
    }
}
