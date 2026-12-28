using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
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
    /// FEAT-132 / FEAT-143 landmarks: each well-formed gateway in the pack's meta.landmarks is a timber arch you ride under, at 1:1
    /// (<see cref="GatewayKit"/>). The posts are collider trunks; the arch is stood again on the finest ground under its posts
    /// until the 1 m tiles are in.
    /// </summary>
    public sealed class Landmarks
    {
        public sealed class Seat
        {
            public GameObject obj;
            public double[][] posts;
            public List<float[]> trunks = new List<float[]>();
            public double res = double.PositiveInfinity;
            /// <summary>the snow under the left and right posts over the lower one's (m), as drawn; not a number: not drawn yet</summary>
            internal double left = double.NaN, right = double.NaN;
            internal GatewayKit kit;
            internal GameObject arch;
            internal readonly List<Mesh> meshes = new List<Mesh>();
        }

        public readonly GameObject root = new GameObject("landmarks");
        public readonly List<Landmark> list;
        public readonly List<Seat> seats = new List<Seat>();
        readonly IPropGround ground;
        readonly HashSet<string> seen = new HashSet<string>();

        public Landmarks(PackMeta meta, IPropGround ground, ColliderFeed feed)
        {
            this.ground = ground;
            list = Parse(meta);
            foreach (var l in list) Build(l, feed);
        }

        /// <summary>FEAT-243: the pack's well-formed gateways (meta.landmarks), [] when it has none</summary>
        public static List<Landmark> Parse(PackMeta meta) => meta.Gateways.Select(g => new Landmark
        {
            id = g.Id, kind = "gateway", name = g.Name, text = g.Text, source = g.Source, x = g.X, y = g.Y, heading = g.Heading,
            span = g.Span, clearance = g.Clearance, sub = g.Sub, start = g.Start,
        }).ToList();

        void Build(Landmark l, ColliderFeed feed)
        {
            var go = new GameObject(l.name);
            go.transform.SetParent(root.transform, false);
            go.transform.localRotation = Quaternion.Euler(0, (float)l.heading, 0);
            double half = l.span / 2;
            // the post bases in pack metres (local +x, across the run, is 90 degrees clockwise of the heading)
            double h = l.heading * Math.PI / 180, ax = Math.Cos(h), ay = -Math.Sin(h);
            var seat = new Seat
            {
                obj = go, kit = new GatewayKit(l.span, l.clearance, l.text, l.sub, SignLook.Font),
                posts = new[] { new[] { l.x - ax * half, l.y - ay * half }, new[] { l.x + ax * half, l.y + ay * half } },
            };
            if (feed != null) foreach (var p in seat.posts) seat.trunks.Add(feed.Cylinder(this, p[0], p[1], GatewayKit.SleeveFoot, 0, 0));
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
            Draw(s, both ? zs[0] - low : 0, both ? zs[1] - low : 0);
        }

        /// <summary>build the arch for the snow at its posts, unless it already stands on it</summary>
        static void Draw(Seat s, double left, double right)
        {
            if (Math.Abs(left - s.left) < 0.01 && Math.Abs(right - s.right) < 0.01) return;
            (s.left, s.right) = (left, right);
            if (s.arch != null) PropMaterial.Destroy(s.arch);
            foreach (var old in s.meshes) PropMaterial.Destroy(old);
            s.meshes.Clear();
            s.arch = new GameObject("arch");
            s.arch.transform.SetParent(s.obj.transform, false);
            var prints = new List<SignPrint>();
            s.meshes.AddRange(BuiltLook.ToMeshes(BuiltDetail.Make(finest =>
            {
                var (mesh, print) = s.kit.Build(left, right, finest);
                prints.Add(print);
                return mesh;
            }), "gateway"));
            s.meshes.Add(SignLook.Letter(s.arch, BuiltLook.Show(s.arch, s.meshes.ToArray()), prints, "gateway lettering", both: true));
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
