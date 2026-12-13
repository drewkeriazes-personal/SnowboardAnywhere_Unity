using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>one gateway from meta.landmarks (TS world/Landmarks.ts Landmark)</summary>
    public sealed class Landmark
    {
        public string id, kind, name, text, source;
        /// <summary>pack metres of the arch's centre; the direction riders pass through it (degrees clockwise from north)</summary>
        public double x, y, heading;
        /// <summary>distance between the post centres, and the lower rail's underside above the snow (m)</summary>
        public double span, clearance;
        public string[] sub;
        public bool start;
    }

    /// <summary>
    /// U-55: FEAT-132 / FEAT-143 landmarks (TS world/Landmarks.ts): each well-formed gateway in the pack's meta.landmarks
    /// is a timber arch you ride under, at 1:1 from Drew's photos: square posts on concrete footings, a lower rail and a top
    /// beam with spacers, a black lettered board, and snow piled as in the photos (meshes in <see cref="LandmarkMeshes"/>).
    /// The posts are collider trunks; the arch re-seats on the finest ground under its posts until the 1 m tiles are in.
    /// </summary>
    public sealed class Landmarks
    {
        // sizes measured from Drew's photos (FEAT-143), metres
        const float POST = 0.42f, RAIL_H = 0.16f, RAIL_D = 0.28f, GAP = 0.19f, SPACER_W = 0.3f, BEAM_H = 0.33f, BEAM_D = 0.36f, BEAM_OVER = 0.6f;
        const float BOARD_LEN = 6.7f, BOARD_H = 0.53f, BOARD_D = 0.1f, BOARD_X = -0.03f, FOOT = 0.58f, FOOT_H = 0.88f, SINK = 1.5f;

        public sealed class Seat
        {
            public GameObject obj;
            public double[][] posts;
            public List<float[]> trunks = new List<float[]>();
            public double res = double.PositiveInfinity;
            public Transform bank;
        }

        public readonly GameObject root = new GameObject("landmarks");
        public readonly List<Landmark> list;
        public readonly List<Seat> seats = new List<Seat>();
        readonly IPropGround ground;
        readonly HashSet<string> seen = new HashSet<string>();
        Material wood, concrete, board, snow;

        public Landmarks(PackMeta meta, IPropGround ground, ColliderFeed feed)
        {
            this.ground = ground;
            list = Parse(meta);
            if (list.Count == 0) return;
            wood = PropMaterial.Lit("timber", "#76604d", 0.9f, 0, LandmarkMeshes.GrainTexture());
            concrete = PropMaterial.Lit("footings", "#6c6a66", 0.95f);
            board = PropMaterial.Lit("sign board", "#121418", 0.7f);
            // a little emissive, like the lettering, so the snow stays white when the arch faces away from the sun (FEAT-143)
            snow = PropMaterial.Lit("snow", "#f6f8fb", 0.85f, 0, null, "#5a5e62");
            foreach (var l in list) Build(l, feed);
        }

        /// <summary>FEAT-243: the pack's well-formed gateways (meta.landmarks), [] when it has none</summary>
        public static List<Landmark> Parse(PackMeta meta)
        {
            var o = new List<Landmark>();
            if (meta.Raw == null || !meta.Raw.TryGetValue("landmarks", out var v) || !(v is List<object> arr)) return o;
            foreach (var e in arr)
            {
                if (!(e is Dictionary<string, object> d)) continue;
                string S(string k) => d.TryGetValue(k, out var x) ? x as string : null;
                double N(string k) => d.TryGetValue(k, out var x) && x is double n && !double.IsNaN(n) && !double.IsInfinity(n) ? n : double.NaN;
                var l = new Landmark
                {
                    id = S("id"), kind = S("kind"), name = S("name"), text = S("text"), source = S("source"),
                    x = N("x"), y = N("y"), heading = N("heading"), span = N("span"), clearance = N("clearance"),
                    sub = d.TryGetValue("sub", out var sb) && sb is List<object> sl ? sl.Select(q => q as string).ToArray() : null,
                    start = d.TryGetValue("start", out var st) && st is bool b && b,
                };
                if (l.kind != "gateway" || l.name == null || l.text == null || new[] { l.x, l.y, l.heading, l.span, l.clearance }.Any(double.IsNaN)) continue;
                o.Add(l);
            }
            return o;
        }

        void Build(Landmark l, ColliderFeed feed)
        {
            var go = new GameObject(l.name);
            go.transform.SetParent(root.transform, false);
            go.transform.localRotation = Quaternion.Euler(0, (float)l.heading, 0);
            float half = (float)l.span / 2, beamLen = (float)l.span + 2 * BEAM_OVER, cl = (float)l.clearance;
            float railY = cl + RAIL_H / 2, gapY = cl + RAIL_H + GAP / 2;
            float beamTop = cl + RAIL_H + GAP + BEAM_H, beamY = beamTop - BEAM_H / 2;
            float boardY = beamTop + BOARD_H / 2, boardTop = beamTop + BOARD_H;
            float postLen = cl + SINK;
            var woodG = new List<Geo>(); var conc = new List<Geo>(); var snowG = new List<Geo>();
            // timber is built long in x so the grain runs along each piece; posts are turned upright
            Geo Timber(float len, float h, float d, float x, float y, float z, bool upright = false)
            {
                var g = Geo.Box(len, h, d);
                if (upright) g.RotateZ(Math.PI / 2);
                return g.Translate(x, y, z);
            }
            foreach (int s in new[] { -1, 1 })
            {
                woodG.Add(Timber(postLen, POST, POST, s * half, postLen / 2 - SINK, 0, true));
                conc.Add(Geo.Box(FOOT, FOOT_H + SINK, FOOT).Translate(s * half, (FOOT_H - SINK) / 2, 0));
            }
            woodG.Add(Timber(beamLen, RAIL_H, RAIL_D, 0, railY, 0));
            foreach (float f in new[] { -1f, -0.5f, 0, 0.5f, 1 }) woodG.Add(Timber(SPACER_W, GAP + 0.02f, RAIL_D - 0.04f, f * half, gapY, 0));
            woodG.Add(Timber(beamLen, BEAM_H, BEAM_D, 0, beamY, 0));
            // the board stands on the top beam between the posts, its lettering on both faces
            PropMaterial.Part(go.transform, "sign board", Geo.Box(BOARD_LEN, BOARD_H, BOARD_D).Translate(BOARD_X, boardY, 0).ToMesh("sign board"), true, board);
            var letters = LandmarkMeshes.BoardTexture(l.text, l.sub, BOARD_LEN / BOARD_H);
            // a little emissive so the white paint still reads bright when the board faces away from the sun, as in the photos
            var face = PropMaterial.Lit("sign lettering", "#ffffff", 0.6f, 0, letters, "#a0a0a0", letters);
            var plane = Geo.Quad(BOARD_LEN - 0.02f, BOARD_H - 0.02f).ToMesh("sign lettering");
            foreach (int s in new[] { 1, -1 })
            {
                var p = PropMaterial.Part(go.transform, "sign lettering", plane, false, face);
                p.transform.localPosition = new Vector3(BOARD_X, boardY, -s * (BOARD_D / 2 + 0.003f));
                if (s < 0) p.transform.localRotation = Quaternion.Euler(0, 180, 0);
            }
            // snow as in the photos: a thick pile on the left end of the top beam, a ledge along the beam either side of
            // the board's left half, hanging down the beam's uphill face over its left 40%, a cap over the right post, a
            // thin line on the board, and a bank burying most of the left footing
            float boardL = BOARD_X - BOARD_LEN / 2, boardR = BOARD_X + BOARD_LEN / 2;
            void Pile(float x0, float x1, float d, float h, float y, float seed, Func<double, double> profile = null) =>
                snowG.Add(LandmarkMeshes.SnowPile(x1 - x0, d, h, seed, profile).Translate((x0 + x1) / 2, y, 0));
            Pile(-beamLen / 2 - 0.03f, boardL + 0.12f, BEAM_D + 0.08f, 0.42f, beamTop, 1.3f, t => 0.55 + 0.45 * Math.Sin(Math.PI * Math.Min(1, t * 1.25)));
            Pile(boardL, -0.3f, BEAM_D + 0.06f, 0.12f, beamTop, 2.9f, t => Math.Pow(1 - t, 0.7));
            Pile(boardR - 0.1f, beamLen / 2 + 0.02f, BEAM_D + 0.04f, 0.13f, beamTop, 4.4f, t => Math.Pow(Math.Sin(Math.PI * t), 0.5));
            Pile(boardL + 0.02f, boardR - 0.02f, BOARD_D + 0.03f, 0.05f, boardTop, 0.7f);
            void Drape(float x0, float x1, float drop, int side, float seed, Func<double, double> profile)
            {
                const float thick = 0.07f;
                snowG.Add(LandmarkMeshes.SnowDrape(x1 - x0, drop, thick, seed, profile).Translate((x0 + x1) / 2, beamTop, side * (BEAM_D / 2 + thick / 2 - 0.01f)));
            }
            float left40 = -beamLen / 2 + 0.4f * beamLen;
            Drape(-beamLen / 2 - 0.02f, left40, 0.27f, 1, 0.4f, t => t < 0.35 ? 1 : Math.Pow(Math.Max(0, 1 - (t - 0.35) / 0.65), 0.8));
            Drape(-beamLen / 2 - 0.02f, boardL, 0.16f, -1, 1.9f, t => 1);
            // its own mesh so Place can centre it on the left post's ground, whichever post is lower
            var bank = PropMaterial.Part(go.transform, "snow bank", LandmarkMeshes.SnowBank(1.1f, 0.72f, 2.2f).ToMesh("snow bank"), true, snow);
            bank.transform.localPosition = new Vector3(-half, 0, 0);
            PropMaterial.Part(go.transform, "timber", Geo.Merge(woodG).ToMesh("timber"), true, wood);
            PropMaterial.Part(go.transform, "footings", Geo.Merge(conc).ToMesh("footings"), true, concrete);
            PropMaterial.Part(go.transform, "snow", Geo.Merge(snowG).ToMesh("snow"), true, snow);
            // the post bases in pack metres (local +x, across the run, is 90 degrees clockwise of the heading)
            double h = l.heading * Math.PI / 180, ax = Math.Cos(h), ay = -Math.Sin(h);
            var seat = new Seat { obj = go, bank = bank.transform, posts = new[] { new[] { l.x - ax * half, l.y - ay * half }, new[] { l.x + ax * half, l.y + ay * half } } };
            if (feed != null) foreach (var p in seat.posts) seat.trunks.Add(feed.Cylinder(this, p[0], p[1], FOOT / 2 + 0.05, 0, 0));
            seats.Add(seat);
            Place(seat, l);
        }

        /// <summary>stand the arch on the lower of the two post grounds, at the finest terrain loaded there</summary>
        void Place(Seat s, Landmark l)
        {
            var zs = s.posts.Select(p => ground.Height(p[0], p[1])).Where(z => !double.IsNaN(z) && !double.IsInfinity(z)).ToList();
            if (zs.Count == 0) return;
            s.res = s.posts.Max(p => ground.FinestRes(p[0], p[1]));
            bool both = zs.Count == s.posts.Length;
            double low = zs.Min();
            // the post trunks follow the ground they stand on (BUG-077)
            for (int i = 0; i < s.trunks.Count; i++) { double z = both ? zs[i] : low; s.trunks[i][3] = (float)(z - 10); s.trunks[i][4] = (float)(z + 10); }
            s.obj.transform.localPosition = WorldFrame.ToUnity(l.x, l.y, low);
            // the snow bank is centred on the left post's own ground so its footing stays buried on a cross-slope
            var b = s.bank.localPosition;
            s.bank.localPosition = new Vector3(b.x, (float)((both ? zs[0] : low) - low), b.z);
        }

        /// <summary>
        /// each frame: re-seat until the posts stand on 1 m tiles; the landmark the rider (rx, ry) just passed through, once a
        /// session. <paramref name="passing"/> false (no rider there: the menu's camera) tests none, so none is used up.
        /// </summary>
        public Landmark Maintain(double rx, double ry, bool passing = true)
        {
            Landmark passed = null;
            for (int i = 0; i < list.Count; i++)
            {
                var l = list[i];
                if (seats[i].res > 1) Place(seats[i], l);
                if (Math.Sqrt((rx - l.x) * (rx - l.x) + (ry - l.y) * (ry - l.y)) < l.span && passing && seen.Add(l.id)) passed = l;
            }
            return passed;
        }
    }
}
