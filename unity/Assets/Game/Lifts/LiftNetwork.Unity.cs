using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The lifts' GameObjects: the ropes, the carpets and the boarding rings under <see cref="Root"/>, and the towers,
    /// stations and carriers every lift shares (<see cref="LiftKit"/>), drawn instanced (<see cref="LiftCarriers"/>).
    /// </summary>
    public sealed partial class LiftNetwork
    {
        public readonly GameObject Root = new GameObject("lifts");
        /// <summary>the boarding rings (game UI: hidden for the eye camera, as TS RideFrame does)</summary>
        public readonly GameObject Markers = new GameObject("lift markers");

        readonly List<GameObject> objects = new List<GameObject>();
        readonly LiftCarriers carriers;
        readonly List<GameObject> rings = new List<GameObject>();
        readonly Material cable, ring, glass;
        /// <summary>every piece made so far, shared by the lifts that use it</summary>
        readonly Dictionary<string, BuiltInstances> pieces = new Dictionary<string, BuiltInstances>();
        /// <summary>how many towers and stations are drawn along lift l</summary>
        public int Standing(LiftRuntime l) => carriers.Stands(lifts.IndexOf(l));
        readonly Mesh ringMesh;
        readonly RoofOver roof;
        /// <summary>the carrier poses last asked for, and whose they are (-1: none's, or of another time)</summary>
        readonly List<Matrix4x4> poses = new List<Matrix4x4>();
        int placed = -1;

        /// <param name="ringRadius">the boarding zone's radius, which the ring draws (m)</param>
        /// <param name="groundReady">
        /// is the terrain drawn over (minX, minY, maxX, maxY) pack metres real (TerrainLod.GroundReady)? Each lift
        /// is hidden until it is under its whole cable; null shows them at once
        /// </param>
        /// <param name="roof">the pack's shelters, which a station under one keeps low for; null: none</param>
        public LiftNetwork(PackStream stream, Transform parent = null, double ringRadius = LiftRide.BOARD_RANGE,
            Func<double, double, double, double, bool> groundReady = null, RoofOver roof = null)
            : this(stream, ShippedContract.Value.LiftTowers, ringRadius, groundReady)
        {
            this.roof = roof;
            Root.transform.SetParent(parent, false);
            Markers.transform.SetParent(Root.transform, false);
            cable = new Material(Resources.Load<Shader>("LiftUnlit"));
            cable.SetColor("_Color", new Color32(0x4a, 0x4f, 0x55, 0xff));
            ring = new Material(Resources.Load<Shader>("LiftUnlit"));
            ring.SetColor("_Color", new Color(1f, 0xd1 / 255f, 0x66 / 255f, 0.45f));
            ring.SetFloat("_Cover", 0);
            ringMesh = RingMesh(Math.Max(0, RingRadius - 2), RingRadius, 96);
            // from the asset, not the shader: it turns GPU instancing on, so a player keeps the instanced variants (the build
            // strips the ones no material asks for)
            glass = new Material(Resources.Load<Material>("CabinGlass"));
            carriers = new LiftCarriers(Root);
            for (int i = 0; i < lifts.Count; i++)
            {
                objects.Add(null); rings.Add(null);
                Draw(i);
            }
        }

        /// <summary>
        /// Move the carriers (TS Lifts.update): <see cref="Advance"/>, then the draw and <see cref="CarrierPoses"/> put each
        /// where the clock has it, when asked. `hide`: the rider's seat, whose nearest carrier is not drawn.
        /// </summary>
        public void Update(double simTime, Vector3? hide = null, LiftRuntime carried = null, double up = 0)
        {
            Advance(simTime, carried, up);
            Clocked();
            for (int i = 0; i < lifts.Count; i++) carriers.Hide(i, hide.HasValue ? NearestCarrier(i, hide.Value) : -1);
        }

        /// <summary>the poses last worked out are of an earlier time</summary>
        void Clocked()
        {
            carriers.Time = time;
            placed = -1;
        }

        partial void PlaceAllCarriers()
        {
            Clocked();
            for (int i = 0; i < lifts.Count; i++) carriers.Hide(i, -1);
        }

        partial void Revealed(int i) => objects[i].SetActive(true);

        partial void Redraw(int i)
        {
            Draw(i);
            placed = -1;
        }

        /// <summary>lift i's carrier nearest `at` across the ground, within 6 m, or -1</summary>
        int NearestCarrier(int i, Vector3 at)
        {
            const float Within = 6;
            var box = carriers.BoundsOf(i);
            if (lifts[i].nCarriers == 0 || Math.Abs(at.x - box.center.x) > box.extents.x + Within
                || Math.Abs(at.z - box.center.z) > box.extents.z + Within) return -1;
            int nearest = -1;
            float away = Within;
            for (int k = 0; k < lifts[i].nCarriers; k++)
            {
                lifts[i].CarrierAt(k, time, tmp);
                var p = WorldFrame.ToUnity(tmp[0], tmp[1], tmp[2]);
                float d = new Vector2(p.x - at.x, p.z - at.z).magnitude;
                if (d < away) { away = d; nearest = k; }
            }
            return nearest;
        }

        /// <summary>
        /// lift l's carrier poses as drawn (object to world), in carrier order; empty for a carpet. Good until the next call or
        /// <see cref="Update"/>
        /// </summary>
        public IReadOnlyList<Matrix4x4> CarrierPoses(LiftRuntime l)
        {
            int i = lifts.IndexOf(l);
            if (placed == i) return poses;
            placed = i;
            poses.Clear();
            Quaternion toB = LiftCarriers.Facing(l, 1), toA = LiftCarriers.Facing(l, -1);
            for (int k = 0; k < l.nCarriers; k++)
            {
                int side = l.CarrierAt(k, time, tmp);
                poses.Add(Matrix4x4.TRS(WorldFrame.ToUnity(tmp[0], tmp[1], tmp[2]), side > 0 ? toB : toA, Vector3.one));
            }
            return poses;
        }

        /// <summary>lift l's carrier left undrawn because the rider's own chair is drawn in its place, else -1</summary>
        public int HiddenCarrier(LiftRuntime l) => carriers.Hidden(lifts.IndexOf(l));

        /// <summary>whether lift l's carriers draw now: it has some and its ropes are drawn</summary>
        public bool DrawsCarriers(LiftRuntime l) => carriers.Drawn(lifts.IndexOf(l));

        /// <summary>the world box lift l is culled by: both ropes and all that stands under or hangs from them</summary>
        public Bounds CarrierBounds(LiftRuntime l) => carriers.BoundsOf(lifts.IndexOf(l));

        /// <summary>destroy in play mode and in the Editor (a still runs in edit mode)</summary>
        internal static void Gone(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        /// <summary>destroy a lift's GameObject and the meshes made for it alone (its ropes or carpet)</summary>
        static void Drop(GameObject go)
        {
            if (go == null) return;
            foreach (Transform c in go.transform) if (c.TryGetComponent<MeshFilter>(out var mf)) Gone(mf.sharedMesh);
            Gone(go);
        }

        /// <summary>destroy every lift, ring and marker, and the materials and meshes this network made</summary>
        public void Dispose()
        {
            carriers.Dispose();
            foreach (var go in objects) Drop(go);
            Gone(Root);
            foreach (var p in pieces.Values) p.Dispose();
            pieces.Clear();
            Gone(ringMesh); Gone(cable); Gone(ring); Gone(glass);
        }

        BuiltInstances Piece(string key, Func<double, BuiltMesh> make) =>
            pieces.TryGetValue(key, out var p) ? p : pieces[key] = new BuiltInstances(BuiltDetail.Make(make), key);

        Vector3 U(double x, double y, double z) => WorldFrame.ToUnity(x, y, z);

        /// <summary>(re)make lift i's GameObject from its runtime</summary>
        void Draw(int i)
        {
            var l = lifts[i];
            Drop(objects[i]);
            var a = l.feature.Stations[0];
            var go = new GameObject($"lift {l.feature.Name ?? "(unnamed)"}");
            go.transform.SetParent(Root.transform, false);
            go.transform.position = U(a[0], a[1], a[2]);
            go.SetActive(shown[i]);
            Vector3 o = go.transform.position;
            objects[i] = go;
            if (l.kind == LiftKind.carpet)
            {
                var path = Array.ConvertAll(l.curve, p => WorldFrame.Point(p[0], p[1], p[2]) - new Float3(o.x, o.y, o.z));
                var belt = Child(go, "carpet", BuiltLook.ToMesh(LiftKit.Carpet(path), "carpet"), BuiltLook.Material);
                carriers.Set(i, l, belt, belt.bounds, new List<(BuiltInstances, List<Matrix4x4>)>(), null);
                PlaceRing(i);
                return;
            }

            // the two ropes
            var verts = new List<Vector3>();
            var idx = new List<int>();
            foreach (int side in new[] { -1, 1 })
            {
                int start = verts.Count;
                foreach (var p in l.curve)
                    verts.Add(U(p[0] + l.lateral[0] * l.RopeAt(side), p[1] + l.lateral[1] * l.RopeAt(side), p[2]) - o);
                for (int k = start; k + 1 < verts.Count; k++) { idx.Add(k); idx.Add(k + 1); }
            }
            var lines = new Mesh { name = "cables", indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            lines.SetVertices(verts);
            lines.SetIndices(idx, MeshTopology.Lines, 0);
            var ropes = Child(go, "cables", lines, cable);
            ropes.shadowCastingMode = ShadowCastingMode.Off;

            var standing = Stood(l);
            var carrier = l.kind == LiftKind.gondola ? Piece("cabin", LiftKit.CabinShell)
                : l.kind == LiftKind.chair ? Piece($"chair {l.seats}", f => LiftKit.Chair(l.seats, f))
                : l.feature.Type == "t-bar" ? Piece("t-bar", f => LiftKit.Tow(true, f)) : Piece("platter", f => LiftKit.Tow(false, f));
            // the carriers ride the ropes: bound them by the ropes and a carrier's reach (TS BUG-075), never by where they are now
            var box = new Bounds(verts[0] + o, Vector3.zero);
            foreach (var v in verts) box.Encapsulate(v + o);
            box.Expand(2 * carrier.Reach);
            foreach (var (piece, stands) in standing)
                foreach (var at in stands) box.Encapsulate(new Bounds(at.GetPosition(), Vector3.one * (2 * piece.Reach)));
            carriers.Set(i, l, ropes, box, standing, carrier, l.kind == LiftKind.gondola ? Glass() : null);
            PlaceRing(i);
        }

        /// <summary>lift l's towers, a piece for each height and gauge, and its two stations, the line leaving along their -z</summary>
        List<(BuiltInstances piece, List<Matrix4x4> stands)> Stood(LiftRuntime l)
        {
            var yaw = Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0);
            bool surface = l.kind == LiftKind.surface;
            var standing = l.towers.GroupBy(t => Math.Round(t[3], 2)).Select(g => (
                surface ? Piece($"surface tower {g.Key}", f => LiftKit.SurfaceTower(g.Key, f))
                    : Piece($"tower {g.Key} {l.gauge}", f => LiftKit.Tower(g.Key, f, l.gauge / 2)),
                g.Select(t => Matrix4x4.TRS(U(t[0] + l.lateral[0] * l.Middle, t[1] + l.lateral[1] * l.Middle, t[2]), yaw, Vector3.one))
                    .ToList())).ToList();
            var kind = l.Station;
            foreach (bool atB in new[] { false, true })
            {
                var s = LiftKit.Stand(l, atB, roof);
                var piece = s.Sheltered ? Piece($"low station {s.High} {s.HutZ}", f => LiftKit.Sheltered(s.High, s.HutZ, f))
                    : Piece($"{kind} station", f => LiftKit.Station(kind, f));
                var turn = atB ? yaw : yaw * Quaternion.Euler(0, 180, 0);
                standing.Add((piece, new List<Matrix4x4> { Matrix4x4.TRS(U(s.X, s.Y, s.Z), turn, Vector3.one) }));
            }
            return standing;
        }

        /// <summary>the dark glass of the line's cabins: one level, so it is gone where the shell's own solid glass takes over</summary>
        BuiltInstances Glass() => pieces.TryGetValue("cabin glass", out var p) ? p
            : pieces["cabin glass"] = new BuiltInstances(new[] { LiftKit.CabinGlass() }, "cabin glass") { Material = glass };

        static MeshRenderer Child(GameObject parent, string name, Mesh mesh, Material material)
        {
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent.transform, false);
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            return r;
        }

        /// <summary>the gold ring on the snow at the loading point, square to the ground (TS Lifts.placeMarker)</summary>
        void PlaceRing(int i)
        {
            var l = lifts[i];
            if (rings[i] == null)
            {
                var g = new GameObject($"marker ring {l.feature.Name ?? "(unnamed)"}", typeof(MeshFilter), typeof(MeshRenderer));
                g.transform.SetParent(Markers.transform, false);
                g.GetComponent<MeshFilter>().sharedMesh = ringMesh;
                var r = g.GetComponent<MeshRenderer>();
                r.sharedMaterial = ring;
                r.shadowCastingMode = ShadowCastingMode.Off;
                rings[i] = g;
            }
            var n = stream.Reader.GroundNormal(l.bottom[0], l.bottom[1], new double[3]);
            rings[i].transform.SetPositionAndRotation(U(l.bottom[0], l.bottom[1], l.bottom[2] + 0.3),
                Quaternion.FromToRotation(Vector3.up, WorldFrame.Dir(n).normalized));
        }

        /// <summary>three.js RingGeometry(inner, outer, segments) laid flat</summary>
        static Mesh RingMesh(double inner, double outer, int seg)
        {
            var v = new Vector3[2 * (seg + 1)];
            var idx = new int[6 * seg];
            for (int k = 0; k <= seg; k++)
            {
                double t = 2 * Math.PI * k / seg;
                float c = (float)Math.Cos(t), s = (float)Math.Sin(t);
                v[2 * k] = new Vector3((float)inner * c, 0, (float)inner * s);
                v[2 * k + 1] = new Vector3((float)outer * c, 0, (float)outer * s);
                if (k == seg) break;
                int j = 6 * k, a = 2 * k;
                idx[j] = a; idx[j + 1] = a + 1; idx[j + 2] = a + 3; idx[j + 3] = a; idx[j + 4] = a + 3; idx[j + 5] = a + 2;
            }
            var m = new Mesh { name = "boarding ring", vertices = v };
            m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
