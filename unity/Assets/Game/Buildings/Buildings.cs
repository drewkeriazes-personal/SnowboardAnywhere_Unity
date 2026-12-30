using System;
using System.Collections.Concurrent;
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
    /// A pack's buildings in the scene: one mesh per 1 km cell, and near the camera the woodwork on them in small squares, built
    /// on a worker. Port of game/src/world/Buildings.ts for what is solid: a footprint per building (the rider stands on its
    /// roof, as a deck), a post per canopy or shelter post, owned by this component and dropped with it. Nothing shows until
    /// <see cref="GroundReady"/> says the terrain under it is real.
    /// </summary>
    public sealed class Buildings : MonoBehaviour, IBuildingColliders
    {
        /// <summary>the camera moved this far (m) in one frame: a spawn or a cut, so the woodwork is built at once</summary>
        const double Jump = 100;
        /// <summary>a cell this near (m) draws its railings apart, with the gaps between their boards. The shader closes a gap
        /// where a pixel is 5 cm, which is 85 m off at 2160p</summary>
        const float SeeThrough = 100;

        sealed class Cell
        {
            public Mesh Mesh;
            public MeshRenderer Drawn;
            /// <summary>its indices before the pieces Low leaves out, and before the railings</summary>
            public int Plain, Solid, All;
            public bool Open;
        }

        /// <summary>is the ground real over (minX, minY, maxX, maxY) pack metres? null shows every cell at once</summary>
        public Func<double, double, double, double, bool> GroundReady;

        ColliderFeed _feed;
        BuildingMesh _town;
        NearTiles _near;
        /// <summary>the shared surfaces, and the ones with gaps, for the railings close by</summary>
        Material _material, _gaps;
        bool _detailed = true;
        (double x, double y) _eye = (double.NaN, double.NaN);

        readonly List<(MeshRenderer r, double minX, double minY)> _waiting = new List<(MeshRenderer, double, double)>();
        readonly List<Cell> _cells = new List<Cell>();
        readonly Dictionary<(int x, int y), MeshRenderer> _tiles = new Dictionary<(int, int), MeshRenderer>();
        readonly ConcurrentQueue<((int x, int y) key, BuiltMesh mesh)> _built = new ConcurrentQueue<((int, int), BuiltMesh)>();
        readonly List<(int x, int y)> _build = new List<(int, int)>(), _drop = new List<(int, int)>();

        /// <summary>chimneys, dormers, balconies and the woodwork close by; off on Low</summary>
        public bool Detailed
        {
            get => _detailed;
            set
            {
                if (_detailed == value) return;
                _detailed = value;
                foreach (var c in _cells) Draw(c, false);
                if (value) return;
                foreach (var k in new List<(int, int)>(_tiles.Keys)) Remove(k);
                _near?.Clear();
                _eye = (double.NaN, double.NaN);
            }
        }

        public void Build(Features features, string slug, ColliderFeed colliders = null)
        {
            var shelters = Shelters.Find(features.Buildings, Shelters.Stations(features.Lifts));
            _town = new BuildingMesh(features.Buildings, shelters, ShippedContract.Value.BigLodge, BuildingDress.RegionOf(slug),
                features.Patios);
            if (colliders != null) Fill(colliders);
            _near = new NearTiles(_town);
            _material = new Material(BuiltLook.Whole) { name = "Buildings" };
            _gaps = new Material(BuiltLook.Material) { name = "Railings" };
            // before the ground, or the snow behind a wall is shaded and then covered
            _material.renderQueue = (int)RenderQueue.Geometry - 10;
            foreach (var cell in _town.Cells())
            {
                var mesh = BuiltCompact.ToMesh(cell.Mesh, $"buildings {cell.Key.x}_{cell.Key.y}");
                var c = new Cell
                {
                    Mesh = mesh, Drawn = Show(mesh, cell.Origin, cell.Key, ShadowCastingMode.On), Plain = cell.Plain, Solid = cell.Solid,
                    All = cell.Mesh.Tri.Count,
                };
                _cells.Add(c);
                Draw(c, false);
            }
        }

        /// <summary>every building's walls and posts into <paramref name="feed"/>, once</summary>
        public void Fill(ColliderFeed feed)
        {
            _feed = feed;
            foreach (var p in _town.Plans) p.Solid(this);
            foreach (var p in _town.Patios) p.Solid(this);
        }

        void Draw(Cell c, bool open)
        {
            c.Open = open;
            if (open) BuiltCompact.Draw(c.Mesh, c.Solid, c.All); else BuiltCompact.Draw(c.Mesh, _detailed ? c.All : c.Plain);
            c.Drawn.sharedMaterials = open ? new[] { _material, _gaps } : new[] { _material };
        }

        void OpenRailings(Vector3 eye)
        {
            foreach (var c in _cells)
            {
                bool open = c.Solid < c.All && c.Drawn.bounds.SqrDistance(eye) < SeeThrough * SeeThrough;
                if (open != c.Open) Draw(c, open);
            }
        }

        /// <summary>keep the woodwork round the camera; every frame, whoever's camera it is</summary>
        public void Follow(Vector3 eye)
        {
            if (!_detailed || _near == null) return;
            var (x, y, _) = WorldFrame.ToPack(eye);
            // a first frame's NaN is a jump too
            if (!(Math.Abs(x - _eye.x) + Math.Abs(y - _eye.y) < Jump)) { Settle(eye); return; }
            _eye = (x, y);
            OpenRailings(eye);
            Ask(x, y);
            foreach (var k in _build)
            {
                var (key, plans, origin, built) = (k, _near.Plans(k), _town.Middle(k, BuildingMesh.TileSize), _built);
                Workers.Run(() => built.Enqueue((key, BuildingMesh.Near(plans, origin))));
            }
            if (_built.TryDequeue(out var done)) Add(done.key, done.mesh);
        }

        /// <summary>all the woodwork round the camera now, on this thread: for a jump and for stills</summary>
        public void Settle(Vector3 eye)
        {
            if (!_detailed || _near == null) return;
            var (x, y, _) = WorldFrame.ToPack(eye);
            _eye = (x, y);
            OpenRailings(eye);
            Ask(x, y);
            foreach (var k in _build) Add(k, BuildingMesh.Near(_near.Plans(k), _town.Middle(k, BuildingMesh.TileSize)));
        }

        void Ask(double x, double y)
        {
            _near.Follow(x, y, _build, _drop);
            foreach (var k in _drop) Remove(k);
        }

        /// <summary>a square's woodwork into the scene, unless it was dropped while it was built or is there already</summary>
        void Add((int x, int y) key, BuiltMesh built)
        {
            if (!_near.Holds(key) || _tiles.ContainsKey(key) || built.Tri.Count == 0) return;
            const double Size = BuildingMesh.TileSize;
            var origin = _town.Middle(key, Size);
            var mesh = BuiltCompact.ToMesh(built, $"woodwork {key.x}_{key.y}");
            // its shadows are finer than the shadow map's texels
            var r = Show(mesh, origin, ((int)Math.Floor(origin.x / 1000), (int)Math.Floor(origin.y / 1000)), ShadowCastingMode.Off);
            var group = r.gameObject.AddComponent<LODGroup>();
            group.localReferencePoint = new Vector3(0, mesh.bounds.center.y, 0);
            group.size = (float)Size;
            group.fadeMode = LODFadeMode.CrossFade;
            // gone at NearTiles.Shown in a 60 degree view, and whole again a little nearer
            float gone = (float)(Size / (2 * Math.Tan(Math.PI / 6) * NearTiles.Shown)) * QualitySettings.lodBias;
            gone = Mathf.Min(gone, 0.9f);
            float fade = Mathf.Clamp01((float)(gone / NearTiles.Whole - gone) / (1 - gone));
            group.SetLODs(new[] { new LOD(gone, new Renderer[] { r }) { fadeTransitionWidth = fade } });
            _tiles[key] = r;
        }

        void Remove((int, int) key)
        {
            if (!_tiles.TryGetValue(key, out var r)) return;
            _tiles.Remove(key);
            _waiting.RemoveAll(w => w.r == r);
            Free(r.GetComponent<MeshFilter>().sharedMesh);
            Free(r.gameObject);
        }

        /// <summary>a mesh about `origin`, hidden until the ground of its 1 km cell is real</summary>
        MeshRenderer Show(Mesh mesh, (double x, double y, double z) origin, (int x, int y) cell, ShadowCastingMode shadows)
        {
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.transform.localPosition = WorldFrame.ToUnity(origin.x, origin.y, origin.z);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.shadowCastingMode = shadows;
            r.receiveShadows = true;
            r.enabled = Ready(cell.x * 1000.0, cell.y * 1000.0);
            if (!r.enabled) _waiting.Add((r, cell.x * 1000.0, cell.y * 1000.0));
            return r;
        }

        /// <summary>a footprint can reach past its cell, so the ground asked for is grown by 200 m</summary>
        bool Ready(double minX, double minY) => GroundReady == null || GroundReady(minX - 200, minY - 200, minX + 1200, minY + 1200);

        /// <summary>the shared textures are globals, which a saved bench scene (TerrainTools) does not carry</summary>
        void Awake() => _ = BuiltLook.Material;

        void Update()
        {
            using var mark = FrameMarks.Of("buildings");
            if (_waiting.Count == 0) return;
            _waiting.RemoveAll(w =>
            {
                if (!Ready(w.minX, w.minY)) return false;
                w.r.enabled = true;
                return true;
            });
        }

        /// <summary>drops the colliders and frees the meshes, which a GameObject's destruction leaves</summary>
        void OnDestroy()
        {
            _feed?.Drop(this);
            foreach (var r in _tiles.Values) if (r != null) Free(r.GetComponent<MeshFilter>().sharedMesh);
            foreach (var c in _cells) Free(c.Mesh);
            Free(_material);
            Free(_gaps);
        }

        /// <summary>DestroyImmediate outside play mode (StillCapture, tests)</summary>
        static void Free(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void IBuildingColliders.Post(double x, double y, double radius, double zBase, double zTop) =>
            _feed.Cylinder(this, x, y, radius, zBase, zTop);

        void IBuildingColliders.Footprint(double[][] pts, double zBase, double zTop) => _feed.Footprint(pts, zBase, zTop);
    }
}
