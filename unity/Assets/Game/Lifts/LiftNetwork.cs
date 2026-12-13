using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// FEAT-441 (U-52): the TS world/Lifts.ts scene side (TS class Lifts, which answers the sims' LiftNetwork). One GameObject per lift under <see cref="Root"/>: its towers,
    /// tower heads, footings and terminals in one static mesh, the two ropes as lines, and a GameObject per carrier moved by
    /// <see cref="Update"/>. Lifts are built at once on whatever ground is loaded, then rebuilt as better ground arrives
    /// (<see cref="Maintain"/>): level 1 once the coarse, mid and far tiles under the line are in, level 2 once the fine
    /// ones are, for lifts whose bottom is within 400 m of the rider. The gold boarding ring under <see cref="Markers"/>.
    ///
    /// For the rider (U-27 / U-29): <see cref="All"/> are the lines (LiftRuntime carries LiftLine's fields),
    /// <see cref="NearestBoardable"/>, <see cref="BoardableNear"/>, LiftRuntime.SeatAt (the seat `up` m from the loading
    /// point) and LiftRuntime.CarrierAt (any carrier's grip at a time). While riding, pass Update the rider's lift and `up`
    /// (BUG-058: the line keeps step with the rider) and the seat as `hide` (that carrier is not drawn: the rider's own chair
    /// is). It is the sims' <see cref="ILiftNetwork"/>: the ride's LiftRide and Outrun ask it about the lines.
    /// </summary>
    public sealed class LiftNetwork : ILiftNetwork
    {
        public readonly GameObject Root = new GameObject("lifts");
        /// <summary>the boarding rings (game UI: hidden for the eye camera, as TS RideFrame does)</summary>
        public readonly GameObject Markers = new GameObject("lift markers");
        /// <summary>BUG-078: the still tools pin the carriers to this time whatever the sim time; null: the sim time</summary>
        public double? CarrierTime;
        /// <summary>
        /// BUG-150: the ring's outer radius (m), the boarding zone itself (the lift ride's boardRange, TS Lifts.ringRadius)
        /// </summary>
        public readonly double RingRadius;

        readonly PackStream stream;
        readonly LiftTowerRule towerRule = ShippedContract.Value.LiftTowers;
        readonly List<LiftRuntime> lifts = new List<LiftRuntime>();
        readonly List<GameObject> objects = new List<GameObject>();
        readonly List<Transform[]> carriers = new List<Transform[]>();
        readonly List<GameObject> rings = new List<GameObject>();
        /// <summary>terrain level each lift was built on: 0 none (station heights only), 1 coarse to far, 2 fine (1 m)</summary>
        readonly List<int> level = new List<int>();
        /// <summary>each lift is drawn (the ground under its cable was real once, or nothing is waited for)</summary>
        readonly List<bool> shown = new List<bool>();
        readonly Func<double, double, double, double, bool> groundReady;
        readonly Material lit, cable, ring;
        readonly Dictionary<string, Mesh> models = new Dictionary<string, Mesh>();
        readonly Mesh ringMesh;
        double maintainAcc, time;
        readonly double[] tmp = new double[3];

        public IReadOnlyList<LiftRuntime> All => lifts;

        /// <param name="ringRadius">the boarding zone's radius, which the ring draws (m)</param>
        /// <param name="groundReady">
        /// is the terrain drawn over (minX, minY, maxX, maxY) pack metres real (TerrainLod.GroundReady)? Each lift
        /// is hidden until it is under its whole cable; null shows them at once
        /// </param>
        public LiftNetwork(PackStream stream, Transform parent = null, double ringRadius = LiftRide.BOARD_RANGE,
            Func<double, double, double, double, bool> groundReady = null)
        {
            this.stream = stream;
            this.groundReady = groundReady;
            RingRadius = ringRadius;
            Root.transform.SetParent(parent, false);
            Markers.transform.SetParent(Root.transform, false);
            lit = new Material(Resources.Load<Shader>("Lift"));
            cable = new Material(Resources.Load<Shader>("LiftUnlit"));
            cable.SetColor("_Color", new Color32(0x4a, 0x4f, 0x55, 0xff));
            ring = new Material(Resources.Load<Shader>("LiftUnlit"));
            ring.SetColor("_Color", new Color(1f, 0xd1 / 255f, 0x66 / 255f, 0.45f));
            ring.SetFloat("_Cover", 0);
            ringMesh = RingMesh(Math.Max(0, RingRadius - 2), RingRadius, 96);
            foreach (var f in stream.Reader.Features.Lifts)
            {
                if (f.Stations == null || f.Stations.Length < 2) continue;
                var rt = LiftRuntime.Build(f, Ground, towerRule);
                lifts.Add(rt); level.Add(0); objects.Add(null); carriers.Add(null); rings.Add(null); shown.Add(groundReady == null);
                Draw(lifts.Count - 1);
            }
        }

        double Ground(double x, double y) => RealGround(stream.Reader, x, y);

        /// <summary>the loaded terrain's height (finest set first), NaN where no tile has loaded (TS Lifts.realGround)</summary>
        public static double RealGround(PackReader r, double x, double y)
        {
            foreach (var s in r.Sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            return double.NaN;
        }

        /// <summary>
        /// Once a frame: rebuild lifts as better ground arrives (TS Lifts.maintain), every 0.5 s, at most `cap` a pass.
        /// Returns how many it rebuilt.
        /// </summary>
        public int Maintain(double dt, double riderX, double riderY, int cap = 2)
        {
            maintainAcc += dt;
            if (maintainAcc < 0.5) return 0;
            maintainAcc = 0;
            return Pass(riderX, riderY, cap, out _);
        }

        /// <summary>
        /// For a still: load the ground under every lift a rider at (x, y) would get (waiting on the tiles), rebuild, and put
        /// the carriers at <see cref="CarrierTime"/> (else 0), as TS cishot polls maintain(1, x, y, Infinity) until settled.
        /// </summary>
        public void Settle(double x, double y, double timeoutS = 600)
        {
            var t0 = DateTime.UtcNow;
            while (true)
            {
                stream.Apply();
                Pass(x, y, int.MaxValue, out bool waiting);
                if (!waiting) break;
                if ((DateTime.UtcNow - t0).TotalSeconds > timeoutS) throw new TimeoutException($"lift ground not loaded after {timeoutS} s");
                Thread.Sleep(2);
            }
            Update(CarrierTime ?? 0);
        }

        int Pass(double riderX, double riderY, int cap, out bool waiting)
        {
            waiting = false;
            int rebuilt = 0;
            var r = stream.Reader;
            for (int i = 0; i < lifts.Count && rebuilt < cap; i++)
            {
                var st = lifts[i].feature.Stations;
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                foreach (var p in st) { x0 = Math.Min(x0, p[0]); x1 = Math.Max(x1, p[0]); y0 = Math.Min(y0, p[1]); y1 = Math.Max(y1, p[1]); }
                x0 -= 30; y0 -= 30; x1 += 30; y1 += 30;
                if (level[i] < 1)
                {
                    bool all = true;
                    foreach (var s in r.Sets) if (s != r.Fine && !stream.Request(s, x0, y0, x1, y1)) all = false;
                    if (all) { Rebuild(i, 1); rebuilt++; } else waiting = true;
                    continue;
                }
                if (level[i] < 2 && r.Fine != null)
                {
                    var b = lifts[i].bottom;
                    if (Geom2D.Length(b[0] - riderX, b[1] - riderY) > 400) continue;
                    if ((x1 - x0) * (y1 - y0) > 4e6) continue; // very long lines: level 1 is enough
                    if (stream.Request(r.Fine, x0, y0, x1, y1)) { Rebuild(i, 2); rebuilt++; } else waiting = true;
                }
            }
            return rebuilt;
        }

        /// <summary>rebuild lift i on the ground loaded now; the runtime keeps its identity (a ride in progress goes on)</summary>
        void Rebuild(int i, int lv)
        {
            LiftRuntime.Build(lifts[i].feature, Ground, towerRule, lifts[i]);
            level[i] = lv;
            Draw(i);
            PlaceCarriers(i, time, null);
        }

        /// <summary>
        /// Move the carriers (TS Lifts.update). `carried` / `up`: the lift the rider rides and how far up it (BUG-058: its
        /// carriers keep step with the rider); `hide`: the rider's seat (Unity), whose nearest carrier is not drawn.
        /// </summary>
        public void Update(double simTime, Vector3? hide = null, LiftRuntime carried = null, double up = 0)
        {
            time = CarrierTime ?? simTime;
            Reveal();
            carried?.KeepStep(time, up);
            for (int i = 0; i < lifts.Count; i++) PlaceCarriers(i, time, hide);
        }

        /// <summary>TS Lifts.reveal: show each lift still hidden once the terrain under its whole cable is real</summary>
        void Reveal()
        {
            for (int i = 0; i < lifts.Count; i++)
            {
                if (shown[i]) continue;
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                foreach (var p in lifts[i].curve)
                {
                    x0 = Math.Min(x0, p[0]); x1 = Math.Max(x1, p[0]); y0 = Math.Min(y0, p[1]); y1 = Math.Max(y1, p[1]);
                }
                if (!groundReady(x0, y0, x1, y1)) continue;
                shown[i] = true;
                objects[i].SetActive(true);
            }
        }

        /// <summary>lift i is drawn (false while the ground under it is still coming)</summary>
        public bool Shown(int i) => shown[i];

        void PlaceCarriers(int i, double t, Vector3? hide)
        {
            var l = lifts[i];
            var tr = carriers[i];
            if (tr == null) return;
            var q = Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0);
            int hideI = -1;
            float hideD = 6;
            for (int k = 0; k < tr.Length; k++)
            {
                l.CarrierAt(k, t, tmp);
                var p = WorldFrame.ToUnity(tmp[0], tmp[1], tmp[2]);
                tr[k].SetPositionAndRotation(p, q);
                if (hide.HasValue)
                {
                    float d = new Vector2(p.x - hide.Value.x, p.z - hide.Value.z).magnitude;
                    if (d < hideD) { hideD = d; hideI = k; }
                }
                if (!tr[k].gameObject.activeSelf) tr[k].gameObject.SetActive(true);
            }
            if (hideI >= 0) tr[hideI].gameObject.SetActive(false);
        }

        /// <summary>Nearest lift whose loading point is within `maxDist` m of a point, or null.</summary>
        public LiftRuntime NearestBoardable(double x, double y, double maxDist = 14)
        {
            LiftRuntime best = null;
            double bd = maxDist;
            foreach (var l in lifts)
            {
                double d = Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y);
                if (d < bd) { bd = d; best = l; }
            }
            return best;
        }

        /// <summary>FEAT-323: every lift whose loading point is within `maxDist` m, nearest first (the lift picker's list).</summary>
        public List<LiftRuntime> BoardableNear(double x, double y, double maxDist)
        {
            var o = new List<(double d, LiftRuntime l)>();
            foreach (var l in lifts)
            {
                double d = Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y);
                if (d < maxDist) o.Add((d, l));
            }
            return o.OrderBy(e => e.d).Select(e => e.l).ToList(); // stable, as JS sort: lifts sharing a loading point keep pack order
        }

        // ---------------------------------------------------------------- ILiftNetwork (the lift ride and Outrun)

        LiftLine ILiftNetwork.nearestBoardable(double x, double y, double maxDist) => NearestBoardable(x, y, maxDist);
        IReadOnlyList<LiftLine> ILiftNetwork.boardableNear(double x, double y, double maxDist) => BoardableNear(x, y, maxDist);
        double ILiftNetwork.rideLength(LiftLine l) => LiftLine.rideLength(l);

        Vec3 ILiftNetwork.seatAt(LiftLine l, double up, Vec3 o)
        {
            ((LiftRuntime)l).SeatAt(up, tmp);
            o.x = tmp[0]; o.y = tmp[1]; o.z = tmp[2];
            return o;
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>destroy in play mode and in the Editor (a still runs in edit mode)</summary>
        static void Gone(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        /// <summary>destroy a lift's GameObject and the meshes made for it alone (its solid and cables; carrier models are shared)</summary>
        static void Drop(GameObject go)
        {
            if (go == null) return;
            foreach (Transform c in go.transform) if (c.TryGetComponent<MeshFilter>(out var mf)) Gone(mf.sharedMesh);
            Gone(go);
        }

        /// <summary>destroy every lift, ring and marker, and the materials and meshes this network made</summary>
        public void Dispose()
        {
            foreach (var go in objects) Drop(go);
            Gone(Root);
            foreach (var m in models.Values) Gone(m);
            models.Clear();
            Gone(ringMesh); Gone(lit); Gone(cable); Gone(ring);
        }

        Mesh Model(string key, Func<Mesh> make)
        {
            if (!models.TryGetValue(key, out var m)) models[key] = m = make();
            return m;
        }

        Vector3 U(double x, double y, double z) => WorldFrame.ToUnity(x, y, z);

        /// <summary>(re)make lift i's GameObject from its runtime</summary>
        void Draw(int i)
        {
            var l = lifts[i];
            Drop(objects[i]);
            var a = l.feature.Stations[0];
            var b = l.feature.Stations[l.feature.Stations.Length - 1];
            var go = new GameObject($"lift {l.feature.Name ?? "(unnamed)"}");
            go.transform.SetParent(Root.transform, false);
            go.transform.position = U(a[0], a[1], a[2]);
            go.SetActive(shown[i]);
            Vector3 o = go.transform.position;
            objects[i] = go;
            var parts = new List<CombineInstance>();
            void Put(Mesh m, Vector3 p, Quaternion q, Vector3 s) => parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(p - o, q, s) });
            var yaw = Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0);

            if (l.kind == LiftKind.carpet)
            {
                var belt = Model("carpet", LiftModels.Carpet);
                for (int k = 0; k + 1 < l.curve.Length; k++)
                {
                    Vector3 p0 = U(l.curve[k][0], l.curve[k][1], l.curve[k][2]), p1 = U(l.curve[k + 1][0], l.curve[k + 1][1], l.curve[k + 1][2]);
                    Put(belt, (p0 + p1) / 2, Quaternion.LookRotation(p1 - p0), new Vector3(1, 1, Vector3.Distance(p0, p1) + 0.05f));
                }
                Solid(go, "carpet", parts, false);
                carriers[i] = null;
                PlaceRing(i);
                return;
            }

            Mesh mast = Model("tower", LiftModels.Tower), head = Model("head", LiftModels.TowerHead), foot = Model("footing", LiftModels.Footing);
            foreach (var t in l.towers)
            {
                Put(mast, U(t[0], t[1], t[2]), Quaternion.identity, new Vector3(1, (float)t[3], 1));
                Put(head, U(t[0], t[1], t[2] + t[3]), yaw, Vector3.one);
                Put(foot, U(t[0], t[1], t[2] - 0.3), Quaternion.identity, Vector3.one);
            }
            var term = Model($"term {l.kind}", () => LiftModels.Terminal(l.kind));
            Put(term, U(a[0], a[1], a[2]), yaw * Quaternion.Euler(0, 180, 0), Vector3.one);
            Put(term, U(b[0], b[1], b[2]), yaw, Vector3.one);
            Solid(go, "towers and terminals", parts, true);

            // the two ropes, lateralOff each side of the centre line
            var verts = new List<Vector3>();
            var idx = new List<int>();
            foreach (int side in new[] { -1, 1 })
            {
                int start = verts.Count;
                foreach (var p in l.curve)
                    verts.Add(U(p[0] + l.lateral[0] * l.lateralOff * side, p[1] + l.lateral[1] * l.lateralOff * side, p[2]) - o);
                for (int k = start; k + 1 < verts.Count; k++) { idx.Add(k); idx.Add(k + 1); }
            }
            var lines = new Mesh { name = "cables", indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            lines.SetVertices(verts);
            lines.SetIndices(idx, MeshTopology.Lines, 0);
            var cg = new GameObject("cables", typeof(MeshFilter), typeof(MeshRenderer));
            cg.transform.SetParent(go.transform, false);
            cg.GetComponent<MeshFilter>().sharedMesh = lines;
            var cr = cg.GetComponent<MeshRenderer>();
            cr.sharedMaterial = cable;
            cr.shadowCastingMode = ShadowCastingMode.Off;

            // carriers
            var cm = l.kind == LiftKind.gondola ? Model("gondola", LiftModels.Gondola)
                : l.kind == LiftKind.surface ? Model(l.feature.Type == "t-bar" ? "tbar" : "platter", () => LiftModels.SurfaceHanger(l.feature.Type == "t-bar"))
                : Model($"chair{l.seats}", () => LiftModels.Chair(l.seats));
            var holder = new GameObject("carriers").transform;
            holder.SetParent(go.transform, false);
            var tr = new Transform[l.nCarriers];
            for (int k = 0; k < tr.Length; k++)
            {
                var c = new GameObject("carrier", typeof(MeshFilter), typeof(MeshRenderer));
                c.transform.SetParent(holder, false);
                c.GetComponent<MeshFilter>().sharedMesh = cm;
                c.GetComponent<MeshRenderer>().sharedMaterial = lit;
                tr[k] = c.transform;
            }
            carriers[i] = tr;
            PlaceRing(i);
        }

        void Solid(GameObject parent, string name, List<CombineInstance> parts, bool shadows)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.CombineMeshes(parts.ToArray(), true, true);
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent.transform, false);
            g.GetComponent<MeshFilter>().sharedMesh = m;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = lit;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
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
