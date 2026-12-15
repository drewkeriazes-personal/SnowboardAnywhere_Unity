using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.People.Tests
{
    /// <summary>
    /// What only Unity can check of the static people: a settled person is baked into one mesh and casts shadows within
    /// 200 m only. The plan, the settle, the show and drop ranges and the posts are dotnet tests (EngineFree.Tests
    /// PeoplePlanTests and PeopleCheckTests). Edit mode, needs packs/vail (SBA_PACKS).
    /// </summary>
    public sealed class PeopleCheckTests
    {
        [Test]
        public void ASettledPersonIsBaked()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack in {dir} (set SBA_PACKS)");
            var pack = PackReader.Load(dir);
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            var people = new StaticPeople(pack, new DemGround(pack), new ColliderFeed());
            try
            {
                StaticPeople.Spot spot = null;
                foreach (var s in people.spots)
                {
                    LoadTiles(pack, s.plan.x, s.plan.y, 160);
                    people.Settle(s);
                    if (s.state == StaticPeople.State.placed) { spot = s; break; }
                }
                Assert.NotNull(spot, "a person settled");
                people.Maintain(spot.x, spot.y);
                int verts = spot.mesh != null ? spot.mesh.GetComponent<MeshFilter>().sharedMesh.vertexCount : 0;
                TestContext.WriteLine($"{spot.plan.id} ({spot.plan.kind}): {verts} vertices");
                Assert.That(spot.mesh != null && verts > 1000, $"settled and baked: {verts} vertices in one mesh");
                Assert.AreEqual(ShadowCastingMode.On, spot.mesh.shadowCastingMode, "casts shadows within 200 m");
                people.Maintain(spot.x + 300, spot.y);
                Assert.AreEqual(ShadowCastingMode.Off, spot.mesh.shadowCastingMode, "no shadows past 200 m, still shown within 450 m");
            }
            finally { people.Destroy(); }
        }

        /// <summary>the fine heights, mask and mogul tiles under a square, read now</summary>
        static void LoadTiles(PackReader pack, double x, double y, double r)
        {
            void Grid(GridMeta g, double size, Func<int, int, bool> load)
            {
                int tx0 = Math.Max(0, (int)Math.Floor((x - r - g.MinX) / size)), tx1 = Math.Min(g.TilesX - 1,
                    (int)Math.Floor((x + r - g.MinX) / size));
                int ty0 = Math.Max(0, (int)Math.Floor((y - r - g.MinY) / size)), ty1 = Math.Min(g.TilesY - 1,
                    (int)Math.Floor((y + r - g.MinY) / size));
                for (int ty = ty0; ty <= ty1; ty++) for (int tx = tx0; tx <= tx1; tx++) load(tx, ty);
            }
            var f = pack.Fine;
            Grid(f.Meta, f.Size, (tx, ty) => f.IsLoaded(tx, ty) || f.LoadTile(tx, ty));
            foreach (var m in new[] { pack.Mask, pack.Moguls })
                if (m != null) Grid(m.Meta, m.Size, (tx, ty) => m.Has(m.Meta.MinX + (tx + 0.5) * m.Size,
                    m.Meta.MinY + (ty + 0.5) * m.Size) || m.LoadTile(tx, ty));
        }
    }
}
