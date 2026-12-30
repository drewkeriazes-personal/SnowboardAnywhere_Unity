using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// What stands in and round the parks: a sign for each jump up where its speed is set
    /// (<see cref="ParkSignPlan"/>), two flags at its lip, a pair of padded posts with discs at each
    /// rail and box, each park's <see cref="ParkEdge"/> of rope and net, the net along a pipe's decks, and its entrance.
    /// Looks from photos: the red poles, tagged rope and padded posts of Snowpark Kreischberg (Commons) and Sundance's park, the pink flags at a lip's corners
    /// (Commons: Wintersports terrain park P1391), the red net at Terry Peak. Built once, still, and not solid. Each park is
    /// two meshes (what casts a shadow, and the rope) in one material, and one see-through net; all their timber is one mesh in the built
    /// surfaces' material.
    /// </summary>
    public sealed class ParkFurniture
    {
        const float PoleHigh = 1.5f, NetPoleHigh = 1.75f, PoleR = 0.025f, RopeR = 0.014f, RopeHigh = 1.25f, Sag = 0.14f;
        const float NetHigh = 1.45f, NetFoot = 0.05f;
        /// <summary>how deep posts go into the snow (m): the drawn ground can differ a little from the ridden one</summary>
        const float Sink = 0.5f;
        /// <summary>the rope's straight pieces a span, and its tags (m)</summary>
        const int RopePieces = 4, Tags = 2;
        const float TagW = 0.1f, TagH = 0.2f;
        const float FlagHigh = 0.95f, FlagW = 0.36f, FlagH = 0.22f;
        /// <summary>a jump sign's foot over the snow (m): his own body, low in the chase view, is not in front of it</summary>
        const float SignFoot = 1.3f;
        const float PadR = 0.14f, PadHigh = 1.3f, DiscR = 0.3f;
        const double PadAside = 1.5;
        const float GateHigh = 3.4f, GatePost = 0.24f, HeadH = 1.25f;

        public readonly GameObject Root = new GameObject("park furniture");
        readonly Func<double, double, double> _height;
        readonly ParkPaintwork _paint;
        readonly Material _net;
        static readonly Coat Timber = Coat.Of(Surface.Timber, "#8a6a48");
        /// <summary>every sign's legs and gate's posts: one mesh, one draw</summary>
        readonly BuiltMesh _timber;
        readonly List<ParkSign> _signs;
        readonly List<ParkEdge> _edges;
        bool _metric;
        /// <summary>where the signs, ropes and entrances stand, for riders to keep off them</summary>
        public IReadOnlyList<ParkSign> Signs => _signs;
        public IReadOnlyList<ParkEdge> Edges => _edges;

        /// <summary>`height`: the ridden ground (pack metres), the parks' built snow included; NaN where there is none</summary>
        public ParkFurniture(Features features, IReadOnlyList<IReadOnlyList<JumpShape>> lines, IReadOnlyList<JibShape> jibs,
            IReadOnlyList<PipeShape> pipes, IReadOnlyList<PipeSnow> pipeSnows, Func<double, double, double> height, bool metric)
        {
            _height = height;
            _metric = metric;
            var jumps = lines.SelectMany(l => l).ToList();
            var edges = new List<ParkEdge>();
            foreach (var park in features.Parks?.Parks ?? new List<Park>())
                if (ParkEdge.Plan(park, features, jumps, jibs, pipeSnows) is ParkEdge edge) edges.Add(edge);
            _signs = ParkSignPlan.Plan(lines, jibs, pipeSnows, edges, out int left);
            if (left > 0) Debug.LogWarning($"Parks: no room for {left} jump sign(s)");
            _edges = edges;
            _paint = new ParkPaintwork(_signs, edges, metric);
            var shader = Resources.Load<Shader>("ParkNet") ?? throw new MissingReferenceException("Resources/ParkNet.shader is missing");
            _net = new Material(shader) { name = "park net" };
            var signs = new SolidMesh();
            _timber = new BuiltMesh();
            foreach (var j in jumps) Flags(signs, j);
            foreach (var s in _signs) Sign(signs, s);
            foreach (var j in jibs) Jib(signs, j);
            if (jumps.Count + jibs.Count > 0) Part("park signs", signs, true);
            foreach (var e in edges) Fence(e.Name, e.Spans, e);
            foreach (var p in pipes) Fence("halfpipe", ParkEdge.AlongPipe(p));
            if (_timber.Tri.Count > 0)
                PropMaterial.Part(Root.transform, "park timber", BuiltLook.ToMesh(_timber, "park timber"), true, BuiltLook.Material);
        }

        /// <summary>the signs' speeds in km/h, or mph (Settings > Units)</summary>
        public bool Metric
        {
            get => _metric;
            set
            {
                if (value == _metric) return;
                _metric = value;
                _paint.Take(new ParkPaintwork(_signs, _edges, value));
            }
        }

        void Part(string name, SolidMesh mesh, bool shadows) =>
            PropMaterial.Part(Root.transform, name, mesh.ToMesh(name), shadows, _paint.Material);

        bool Ground(double x, double y, out Vector3 at)
        {
            double z = _height(x, y);
            at = double.IsNaN(z) ? default : WorldFrame.ToUnity(x, y, z);
            return !double.IsNaN(z);
        }

        /// <summary>the reader's right and the way he looks, for a rider heading `heading` (radians clockwise from north)</summary>
        static (Vector3 right, Vector3 ahead) Facing(double heading) =>
            (WorldFrame.Dir(Math.Cos(heading), -Math.Sin(heading), 0), WorldFrame.Dir(Math.Sin(heading), Math.Cos(heading), 0));

        /// <summary>pennants at the lip's corners</summary>
        void Flags(SolidMesh m, JumpShape j)
        {
            var (right, _) = Facing(j.Heading);
            double half = j.Spec.Width / 2;
            foreach (int side in new[] { -1, 1 })
            {
                j.Point(j.LipS - 0.15, side * (half - 0.05), out double fx, out double fy);
                if (!Ground(fx, fy, out var foot)) continue;
                var top = foot + Vector3.up * FlagHigh;
                m.Rod(foot - Vector3.up * Sink, top, 0.015f, 5, _paint.Pink.center, true);
                var corner = top - Vector3.up * FlagH - (side < 0 ? right * FlagW : Vector3.zero);
                m.TwoSided(corner, right * FlagW, Vector3.up * FlagH, _paint.Pink);
            }
        }

        /// <summary>a jump's sign, turned to a rider coming down its line</summary>
        void Sign(SolidMesh m, ParkSign s)
        {
            var (right, ahead) = Facing(s.Jump.Heading);
            if (Ground(s.X, s.Y, out var at))
                Board(m, at, right, ahead, (float)ParkSignPlan.Width, (float)ParkSignPlan.Height, SignFoot, _paint.Sign(s));
        }

        /// <summary>a panel facing the rider on two timber legs</summary>
        void Board(SolidMesh m, Vector3 foot, Vector3 right, Vector3 ahead, float w, float h, float lift, Rect face)
        {
            for (int i = 0; i < 2; i++)
            {
                var at = foot + ahead * 0.06f + right * ((i - 0.5f) * (w - 0.2f));
                float high = lift + h * 0.9f + Sink;
                Post(at, right, ahead, 0.09f, high);
            }
            m.Box(foot + Vector3.up * (lift + h / 2), right * w, Vector3.up * h, ahead * 0.03f, face, _paint.Grey);
        }

        /// <summary>a square timber post `high` m long, sunk into the snow at `foot`, its corners eased</summary>
        void Post(Vector3 foot, Vector3 right, Vector3 ahead, float wide, float high)
        {
            Float3 F(Vector3 v) => new Float3(v.x, v.y, v.z);
            _timber.Box(F(foot + Vector3.up * (high / 2 - Sink)), F(right * wide), new Float3(0, high, 0), F(ahead * wide), Timber,
                0.08 * wide);
        }

        void Jib(SolidMesh m, JibShape j)
        {
            var (right, ahead) = Facing(j.Heading);
            foreach (int side in new[] { -1, 1 })
            {
                j.Point(0, side * (j.HalfTop + PadAside), out double x, out double y);
                if (!Ground(x, y, out var foot)) continue;
                var top = foot + Vector3.up * PadHigh;
                m.Rod(foot - Vector3.up * Sink, top, PadR, 10, _paint.Pad.center, true);
                m.Disc(top + Vector3.up * (DiscR - 0.05f), right, Vector3.up, ahead * 0.04f, DiscR, 20,
                    j.Type == JibType.Rail ? _paint.RailDisc : _paint.BoxDisc, _paint.Pad.center);
            }
        }

        /// <summary>a fence of `spans`, with the entrance of `gate`'s park when it has one</summary>
        void Fence(string name, IReadOnlyList<EdgeSpan> spans, ParkEdge gate = null)
        {
            SolidMesh poles = new SolidMesh(), rope = new SolidMesh();
            var net = new NetMesh();
            for (int i = 0; i < spans.Count; i++)
            {
                var s = spans[i];
                if (!Ground(s.X0, s.Y0, out var a) || !Ground(s.X1, s.Y1, out var b)) continue;
                Pole(poles, a, s.Net);
                bool ends = i + 1 == spans.Count || spans[i + 1].X0 != s.X1 || spans[i + 1].Y0 != s.Y1;
                if (ends) Pole(poles, b, s.Net);
                Span(rope, net, s, a, b);
            }
            if (gate != null) Gate(poles, gate);
            Part("park edge " + name, poles, true);
            Part("park rope " + name, rope, false);
            if (net.Any) PropMaterial.Part(Root.transform, "park net " + name, net.ToMesh("park net"), false, _net)
                .GetComponent<MeshRenderer>().receiveShadows = false;
        }

        void Pole(SolidMesh m, Vector3 foot, bool net) =>
            m.Rod(foot - Vector3.up * Sink, foot + Vector3.up * (net ? NetPoleHigh : PoleHigh), PoleR, 5, _paint.Red.center, true);

        /// <summary>a span's rope, sagging, with its tags; or its net, following the snow between the poles</summary>
        void Span(SolidMesh rope, NetMesh net, EdgeSpan s, Vector3 a, Vector3 b)
        {
            var along = b - a;
            Vector3 prev = default;
            for (int k = 0; k <= RopePieces; k++)
            {
                float u = (float)k / RopePieces;
                var foot = Vector3.Lerp(a, b, u);
                if (Ground(s.X0 + (s.X1 - s.X0) * u, s.Y0 + (s.Y1 - s.Y0) * u, out var snow)) foot.y = snow.y;
                float over = Mathf.Lerp(a.y, b.y, u) + RopeHigh - Sag * 4 * u * (1 - u);
                var at = new Vector3(foot.x, s.Net ? foot.y + NetHigh : Mathf.Max(over, foot.y + 0.4f), foot.z);
                if (s.Net) net.Column(foot + Vector3.up * NetFoot, NetHigh - NetFoot, along.magnitude * u, k > 0);
                if (k > 0) rope.Rod(prev, at, RopeR, 4, _paint.Rope.center);
                prev = at;
            }
            if (s.Net) return;
            var tag = along.normalized * TagW;
            for (int k = 0; k < Tags; k++)
            {
                float u = (k + 0.5f) / Tags;
                var at = Vector3.Lerp(a, b, u) + Vector3.up * (RopeHigh - Sag * 4 * u * (1 - u) - TagH);
                rope.TwoSided(at, tag, Vector3.up * TagH, _paint.Rope);
            }
        }

        /// <summary>two timber posts with the park's name between them, and the freestyle terrain board beside the opening</summary>
        void Gate(SolidMesh m, ParkEdge e)
        {
            var (right, ahead) = Facing(e.GateHeading);
            double c = Math.Cos(e.GateHeading), s = Math.Sin(e.GateHeading);
            bool Beside(double t, out Vector3 at) => Ground(e.GateX + c * t, e.GateY - s * t, out at);
            if (!Beside(-ParkEdge.GateHalf, out var left) || !Beside(ParkEdge.GateHalf, out var far)) return;
            float head = Mathf.Max(left.y, far.y) + GateHigh, wide = (float)ParkEdge.GateHalf * 2;
            foreach (var foot in new[] { left, far })
            {
                float high = head + HeadH + 0.15f - foot.y + Sink;
                Post(foot, right, ahead, GatePost, high);
            }
            var middle = new Vector3((left.x + far.x) / 2, head + HeadH / 2, (left.z + far.z) / 2);
            m.Box(middle, right * (wide - GatePost), Vector3.up * HeadH, ahead * 0.08f, _paint.Name(e), _paint.Timber);
            if (Beside(-ParkEdge.GateHalf - 1.6, out var board))
                Board(m, board - ahead * 0.6f, right, ahead, 1.2f, 1.8f, 0.7f, _paint.Freestyle);
        }

        /// <summary>the net's strips: metres along it, up from its foot and its height, for ParkNet.shader's grid</summary>
        sealed class NetMesh
        {
            readonly List<Vector3> _pos = new List<Vector3>(), _uv = new List<Vector3>();
            readonly List<int> _tri = new List<int>();

            public bool Any => _tri.Count > 0;

            /// <summary>the net's edge `along` m from its span's start, joined to the one before it when `join`</summary>
            public void Column(Vector3 foot, float high, float along, bool join)
            {
                int o = _pos.Count;
                _pos.Add(foot); _pos.Add(foot + Vector3.up * high);
                _uv.Add(new Vector3(along, 0, high)); _uv.Add(new Vector3(along, high, high));
                if (join) _tri.AddRange(new[] { o - 2, o - 1, o, o, o - 1, o + 1 });
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(_pos); m.SetUVs(0, _uv); m.SetTriangles(_tri, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
