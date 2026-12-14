using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A time trial course drawn in the world: two see-through walls at the off-course limit either side of the route (the
    /// stretch round the rider only, red and pulsing while the rider is outside) and columns of light over the finish and
    /// the next checkpoint; while armed, a gold band across each start line and, at a shared start, a lane per course
    /// forking to its line. Port of the route half of game/src/world/TrialWorld.ts.
    /// </summary>
    public sealed class TrialRoute
    {
        /// <summary>wall height (m), and the stretch drawn: a third of the span behind the rider, the span ahead (m)</summary>
        public const double WallHeight = 4, WallSpan = 260;
        /// <summary>a wall vertex every Step m; the side direction from Smooth m either way, so bends stay clean</summary>
        const double Step = 5, Smooth = 30;
        /// <summary>the walls fade in and out over this many metres at the course's ends; their foot's alpha</summary>
        const double EndFade = 40, FootAlpha = 0.32;
        const int IndicesPerSection = 6;
        /// <summary>three's setRGB values, which are linear</summary>
        static readonly Vector4 Tint = new Vector4(0.75f, 0.9f, 1, 1);

        public GameObject Root { get; } = new GameObject("time trial route");
        /// <summary>the course whose walls are built, or null</summary>
        public Course WallCourse { get; private set; }
        /// <summary>each wall vertex pair's distance along <see cref="WallCourse"/> (m)</summary>
        public double[] WallCum { get; private set; } = Array.Empty<double>();
        public MeshRenderer[] Walls { get; } = new MeshRenderer[2];
        public GameObject FinishBeacon { get; }
        public GameObject CheckBeacon { get; }
        public Material WallMaterial { get; }
        /// <summary>the fork's lane walls and the start lines' bands (null mesh: nothing armed)</summary>
        public MeshRenderer Lanes { get; }
        public MeshRenderer Bands { get; }

        /// <summary>lane wall and start band heights (m)</summary>
        const double LaneHeight = 2.5, BandHeight = 1.2;
        static readonly Color Gold = Canvas2D.Hex("#facc15");
        StartLine[] _startShown = Array.Empty<StartLine>();

        readonly IGround _ground;
        readonly Mesh[] _wallMeshes = new Mesh[2];

        /// <summary>the route on <paramref name="ground"/> (the ground the rider rides, bridge decks and all)</summary>
        public TrialRoute(IGround ground)
        {
            _ground = ground;
            var shader = Resources.Load<Shader>("TrialRoute");
            WallMaterial = new Material(shader) { name = "trial walls" };
            WallMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            WallMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            for (int k = 0; k < 2; k++)
            {
                _wallMeshes[k] = new Mesh { name = "trial wall" };
                var go = PropMaterial.Part(Root.transform, "trial wall", _wallMeshes[k], false, WallMaterial);
                Walls[k] = go.GetComponent<MeshRenderer>();
                Walls[k].sortingOrder = 3; // after the other see-through things, as TS's renderOrder
                go.SetActive(false);
            }
            Lanes = StartPart("trial lanes", shader, Color.white);
            Bands = StartPart("trial start lines", shader, Gold);
            FinishBeacon = Beacon("finish beacon", 1.2f, 3.5f, 160, 24, "#ffd23f", shader);
            CheckBeacon = Beacon("checkpoint beacon", 0.6f, 1.6f, 40, 16, "#7dd3fc", shader);
        }

        /// <summary>an open cone of light standing on its base, wide at the foot, additive</summary>
        GameObject Beacon(string name, float top, float bottom, float height, int segments, string color, Shader shader)
        {
            var mesh = Geo.Cylinder(top, bottom, height, segments, true).Translate(0, height / 2, 0).ToMesh(name);
            mesh.colors = Enumerable.Repeat(Color.white, mesh.vertexCount).ToArray();
            var m = new Material(shader) { name = name };
            Color tint = Canvas2D.Hex(color);
            tint.a = 0.35f;
            m.SetColor("_Color", tint);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            var go = PropMaterial.Part(Root.transform, name, mesh, false, m);
            go.SetActive(false);
            return go;
        }

        MeshRenderer StartPart(string name, Shader shader, Color tint)
        {
            var m = new Material(shader) { name = name };
            m.SetColor("_Color", tint);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            var go = PropMaterial.Part(Root.transform, name, new Mesh { name = name }, false, m);
            go.SetActive(false);
            return go.GetComponent<MeshRenderer>();
        }

        /// <summary>
        /// The armed start's <paramref name="lines"/> (null or empty: none): a band across each, and with two or more a
        /// lane per course from its start to its line, its walls faded where they run inside another lane, so the lanes
        /// read as one way in that splits.
        /// </summary>
        public void ShowStart(IReadOnlyList<StartLine> lines)
        {
            bool on = lines != null && lines.Count > 0;
            Bands.gameObject.SetActive(on);
            Lanes.gameObject.SetActive(on && lines.Count > 1);
            if (!on || (lines.Count == _startShown.Length && lines.All(_startShown.Contains))) return;
            _startShown = lines.ToArray();
            var bands = new StripBuilder();
            foreach (var l in lines)
            {
                double sx = -l.DirY, sy = l.DirX;
                var across = new List<(double, double, float)>();
                for (double o = -TrialStarts.HalfWidth; o <= TrialStarts.HalfWidth + 1e-9; o += 2)
                    across.Add((l.X + sx * o, l.Y + sy * o, (float)FootAlpha));
                bands.Strip(across, BandHeight, _ground);
            }
            bands.Into(Bands.GetComponent<MeshFilter>().sharedMesh);
            var lanes = new StripBuilder();
            if (lines.Count > 1)
                foreach (var l in lines)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var wall = new List<(double, double, float)>();
                        for (double d = 0; ; d = Math.Min(l.Along, d + Step))
                        {
                            var (sx, sy) = Side(l.Course, d);
                            var p = Courses.pointAt(l.Course, d);
                            double x = p[0] + sx * TrialStarts.HalfWidth * sign, y = p[1] + sy * TrialStarts.HalfWidth * sign;
                            wall.Add((x, y, InsideAnother(lines, l, x, y) ? 0 : (float)FootAlpha));
                            if (d >= l.Along) break;
                        }
                        lanes.Strip(wall, LaneHeight, _ground);
                    }
            lanes.Into(Lanes.GetComponent<MeshFilter>().sharedMesh);
        }

        /// <summary>is (x, y) inside another line's lane, above that line</summary>
        static bool InsideAnother(IReadOnlyList<StartLine> lines, StartLine own, double x, double y) => lines.Any(o =>
        {
            if (o == own) return false;
            var n = Courses.nearestOnCourse(o.Course, x, y);
            return n.dist < TrialStarts.HalfWidth - 0.01 && n.along <= o.Along;
        });

        /// <summary>the unit vector to the course's left at <paramref name="d"/>, from <see cref="Smooth"/> m either way</summary>
        static (double x, double y) Side(Course c, double d)
        {
            double[] a = Courses.pointAt(c, Math.Max(0, d - Smooth)), b = Courses.pointAt(c, Math.Min(c.length, d + Smooth));
            double dx = b[0] - a[0], dy = b[1] - a[1], l = Geom2D.Length(dx, dy);
            if (l == 0) l = 1;
            return (dy / l, -dx / l);
        }

        /// <summary>see-through walls standing on the ground along polylines: foot alpha per point, a clear top</summary>
        sealed class StripBuilder
        {
            readonly List<Vector3> _pos = new List<Vector3>();
            readonly List<Color> _col = new List<Color>();
            readonly List<int> _idx = new List<int>();

            public void Strip(List<(double x, double y, float alpha)> pts, double height, IGround ground)
            {
                int first = _pos.Count;
                foreach (var (x, y, alpha) in pts)
                {
                    double g = ground.groundHeight(x, y);
                    _pos.Add(WorldFrame.ToUnity(x, y, g)); _pos.Add(WorldFrame.ToUnity(x, y, g + height));
                    _col.Add(new Color(1, 1, 1, alpha)); _col.Add(new Color(1, 1, 1, 0));
                }
                for (int i = 1; i < pts.Count; i++)
                {
                    int a = first + (i - 1) * 2, b = first + i * 2;
                    _idx.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            }

            public void Into(Mesh m)
            {
                m.Clear();
                m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(_pos);
                m.SetColors(_col);
                m.SetTriangles(_idx, 0, true);
            }
        }

        /// <summary>everything hidden</summary>
        public void Hide()
        {
            ShowStart(null);
            foreach (var w in Walls) w.gameObject.SetActive(false);
            FinishBeacon.SetActive(false);
            CheckBeacon.SetActive(false);
        }

        /// <summary>
        /// Course <paramref name="c"/>'s walls round <paramref name="along"/> (the rider's progress, m), the finish beacon,
        /// and the checkpoint beacon at <paramref name="next"/> (the next target, m) unless that is the finish; the walls
        /// pulse red while <paramref name="outside"/>, on the clock <paramref name="time"/> (s).
        /// </summary>
        public void Show(Course c, double along, double next, double time, bool outside)
        {
            if (c != WallCourse) BuildWalls(c);
            var (first, last) = DrawnSections(WallCum, along);
            var range = new SubMeshDescriptor(first * IndicesPerSection, Math.Max(0, last - first) * IndicesPerSection);
            for (int k = 0; k < 2; k++)
            {
                Walls[k].gameObject.SetActive(true);
                _wallMeshes[k].SetSubMesh(0, range, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
            WallMaterial.SetVector("_Color", WallColor(time, outside));
            FinishBeacon.SetActive(true);
            FinishBeacon.transform.localPosition = OnGround(c.finish[0], c.finish[1]);
            bool check = next < c.length - 1;
            CheckBeacon.SetActive(check);
            if (check)
            {
                var p = Courses.pointAt(c, next);
                CheckBeacon.transform.localPosition = OnGround(p[0], p[1]);
            }
        }

        Vector3 OnGround(double x, double y) => WorldFrame.ToUnity(x, y, _ground.groundHeight(x, y));

        /// <summary>the walls' colour (linear): the tint, or a red pulsing at 10 rad/s while outside</summary>
        public static Vector4 WallColor(double time, bool outside) =>
            outside ? new Vector4(1, (float)(0.35 + 0.15 * Math.Sin(time * 10)), 0.35f, 1) : Tint;

        /// <summary>the wall sections drawn for progress <paramref name="along"/>: first to last vertex pair</summary>
        public static (int first, int last) DrawnSections(double[] cum, double along)
        {
            int first = 0;
            while (first < cum.Length - 1 && cum[first + 1] < along - WallSpan / 3) first++;
            int last = first;
            while (last < cum.Length - 1 && cum[last] < along + WallSpan) last++;
            return (first, last);
        }

        void BuildWalls(Course c)
        {
            int n = Math.Max(2, (int)Math.Ceiling(c.length / Step) + 1);
            var cum = new double[n];
            var pos = new[] { new Vector3[n * 2], new Vector3[n * 2] };
            var col = new Color[n * 2];
            for (int i = 0; i < n; i++)
            {
                double d = Math.Min(c.length, i * Step);
                double[] p = Courses.pointAt(c, d), a = Courses.pointAt(c, Math.Max(0, d - Smooth));
                double[] b = Courses.pointAt(c, Math.Min(c.length, d + Smooth));
                double dx = b[0] - a[0], dy = b[1] - a[1], l = Geom2D.Length(dx, dy);
                if (l == 0) l = 1;
                double sideX = dy / l, sideY = -dx / l;
                cum[i] = d;
                for (int k = 0; k < 2; k++)
                {
                    int sign = 2 * k - 1;
                    double x = p[0] + sideX * TimeTrial.OFF_COURSE * sign, y = p[1] + sideY * TimeTrial.OFF_COURSE * sign;
                    double g = _ground.groundHeight(x, y);
                    pos[k][2 * i] = WorldFrame.ToUnity(x, y, g);
                    pos[k][2 * i + 1] = WorldFrame.ToUnity(x, y, g + WallHeight);
                }
                double fade = Math.Min(1, Math.Min(d / EndFade, (c.length - d) / EndFade));
                col[2 * i] = new Color(1, 1, 1, (float)(FootAlpha * fade));
                col[2 * i + 1] = new Color(1, 1, 1, 0);
            }
            var idx = new int[(n - 1) * IndicesPerSection];
            for (int i = 1, j = 0; i < n; i++)
            {
                int a = (i - 1) * 2, b = i * 2;
                idx[j++] = a; idx[j++] = a + 1; idx[j++] = b; idx[j++] = a + 1; idx[j++] = b + 1; idx[j++] = b;
            }
            for (int k = 0; k < 2; k++)
            {
                var m = _wallMeshes[k];
                m.Clear();
                m.indexFormat = IndexFormat.UInt32;
                m.vertices = pos[k];
                m.colors = col;
                m.SetIndices(idx, MeshTopology.Triangles, 0, true);
            }
            WallCum = cum;
            WallCourse = c;
        }

        /// <summary>destroy the meshes and materials</summary>
        public void Destroy()
        {
            var owned = new System.Collections.Generic.HashSet<UnityEngine.Object>();
            foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                owned.Add(r.GetComponent<MeshFilter>().sharedMesh);
                owned.Add(r.sharedMaterial);
            }
            foreach (var o in owned) PropMaterial.Destroy(o);
            PropMaterial.Destroy(Root);
        }
    }
}
