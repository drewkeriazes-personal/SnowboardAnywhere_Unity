using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// FEAT-442 (U-53): TS world/Buildings.ts. Buildings extruded from the pack's footprints (features.json), merged into
    /// one mesh per 1 km cell (a footprint is binned by its first point), with the lift station shelters drawn open.
    /// Colliders go through U-29's <see cref="ColliderFeed"/> for the session: a footprint per solid building (the rider
    /// stands on its roof, as a deck), a post per canopy or shelter post (owned by this component, dropped with it).
    /// BUG-088: a cell stays hidden until <see cref="GroundReady"/> says the terrain under it is real.
    /// </summary>
    public sealed class Buildings : MonoBehaviour, IBuildingColliders
    {
        /// <summary>vertex-coloured, sunlit (Buildings.mat)</summary>
        public Material material;
        /// <summary>draw <see cref="BuildingMesh.Hero"/> in real materials (-heroes)</summary>
        public bool heroes;
        /// <summary>BUG-088: is the ground real over (minX, minY, maxX, maxY) pack metres? null shows every cell at once</summary>
        public Func<double, double, double, double, bool> GroundReady;

        ColliderFeed feed;
        readonly List<(MeshRenderer r, double minX, double minY)> waiting = new List<(MeshRenderer, double, double)>();
        readonly List<Mesh> meshes = new List<Mesh>();

        public void Build(Features features, ColliderFeed colliders = null)
        {
            feed = colliders;
            var shelters = Shelters.Find(features.Buildings, Shelters.Stations(features.Lifts));
            var dressed = heroes ? new List<DressedBuilding>() : null;
            foreach (var (k, m) in BuildingMesh.Cells(features, shelters, feed == null ? null : this, ShippedContract.Value.BigLodge, dressed))
            {
                var go = new GameObject($"buildings {k.x}_{k.y}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                var mesh = ToMesh(m, go.name);
                meshes.Add(mesh);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
                Wait(r, k.x, k.y);
            }
            if (dressed == null) return;
            foreach (var d in dressed)
            {
                var levels = BuiltLook.ToMeshes(d.Levels, BuildingMesh.Hero);
                meshes.AddRange(levels);
                var go = new GameObject(BuildingMesh.Hero);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = WorldFrame.ToUnity(d.Origin.x, d.Origin.y, d.Origin.z);
                foreach (var r in BuiltLook.Show(go, levels)) Wait(r, Math.Floor(d.Origin.x / 1000), Math.Floor(d.Origin.y / 1000));
            }
        }

        /// <summary>hide a renderer until the ground of the 1 km cell (cellX, cellY) is real</summary>
        void Wait(MeshRenderer r, double cellX, double cellY)
        {
            r.enabled = GroundReady == null;
            if (!r.enabled) waiting.Add((r, cellX * 1000, cellY * 1000));
        }

        static Mesh ToMesh(MeshBuf m, string name)
        {
            int n = m.Count;
            var v = new Vector3[n];
            var nor = new Vector3[n];
            var col = new Color[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = WorldFrame.ToUnity(m.pos[3 * i], m.pos[3 * i + 1], m.pos[3 * i + 2]);
                nor[i] = WorldFrame.Dir(m.nor[3 * i], m.nor[3 * i + 1], m.nor[3 * i + 2]);
                col[i] = new Color(m.col[3 * i], m.col[3 * i + 1], m.col[3 * i + 2]);
            }
            // TS winds counter-clockwise seen from outside in a right-handed frame; Unity is left-handed (z north), so each
            // triangle's last two indices swap (as the terrain's ChunkMesh)
            var idx = new int[m.idx.Count];
            for (int t = 0; t < idx.Length; t += 3) { idx[t] = m.idx[t]; idx[t + 1] = m.idx[t + 2]; idx[t + 2] = m.idx[t + 1]; }
            var mesh = new Mesh { name = name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = v, normals = nor, colors = col };
            mesh.SetTriangles(idx, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// BUG-088: show each cell once the ground under it is real; a footprint can reach past its cell, so the rect is
        /// grown by 200 m.
        /// </summary>
        void Update()
        {
            using var mark = FrameMarks.Of("buildings");
            if (waiting.Count == 0 || GroundReady == null) return;
            waiting.RemoveAll(w =>
            {
                if (!GroundReady(w.minX - 200, w.minY - 200, w.minX + 1200, w.minY + 1200)) return false;
                w.r.enabled = true;
                return true;
            });
        }

        /// <summary>drops the colliders and frees the cell meshes (a GameObject's destruction leaves them); DestroyImmediate outside play mode (StillCapture, tests)</summary>
        void OnDestroy()
        {
            feed?.Drop(this);
            foreach (var m in meshes) if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        }

        void IBuildingColliders.Post(double x, double y, double radius, double zBase, double zTop) => feed.Cylinder(this, x, y, radius, zBase, zTop);

        void IBuildingColliders.Footprint(double[][] pts, double zBase, double zTop) => feed.Footprint(pts, zBase, zTop);
    }
}
