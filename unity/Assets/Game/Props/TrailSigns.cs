using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The trail signs of a resort: the pack's own (<see cref="TrailSignPack"/>), or for a pack that carries none the signs
    /// <see cref="TrailSignSites"/>' rule asks for, each where <see cref="TrailSignPlace"/> stands it; the rule is also what made
    /// the pack's. How they look is <see cref="TrailSignKit"/>'s. They are planned and built on worker threads and stood one a
    /// frame at most, the nearest first, once the ground and the mask under them are loaded, and again on finer ground. Far ones are
    /// freed. The padded posts are solid near the rider; the panels are over his head or let him through.
    /// </summary>
    public sealed class TrailSigns
    {
        /// <summary>stood within Near of the streaming focus, where a panel is a pixel high, and freed past Gone; posts are solid
        /// within PostNear (m)</summary>
        const double Near = 800, Gone = 1000, PostNear = 200;
        const double PostR = 0.17, PostHigh = 2.2;
        /// <summary>signs whose places can touch: the earlier in the plan is placed first, so they stand the same whichever way
        /// the rider comes (m)</summary>
        const double Neighbours = 100;
        /// <summary>people keep this far from a sign, and this far off the last metres it is read from (m)</summary>
        const double PeopleAway = 8, PeopleAside = 3;

        public sealed class Sign
        {
            public TrailSignSite Site;
            public TrailSignKit Kit;
            /// <summary>null until the ground is in, and for good (with Done) when there is no place for it</summary>
            public TrailSignSpot? Spot;
            public bool Done;
            /// <summary>the ground at its left and right posts (pack metres), and the terrain it came from (infinity: not seated)</summary>
            public double Left = double.NaN, Right = double.NaN, Res = double.PositiveInfinity;
            public bool Solid;
            public GameObject Drawn;
            internal readonly List<Sign> Before = new List<Sign>();
            internal readonly List<Mesh> Meshes = new List<Mesh>();
            internal double Away(double x, double y) => Geom2D.Length(x - Site.X, y - Site.Y);
        }

        sealed class Plan
        {
            public TrailSignPlace Place;
            public readonly List<Sign> Signs = new List<Sign>();
        }

        /// <summary>a sign's levels, made off the main thread for the ground it had when it was asked for</summary>
        sealed class Build
        {
            public Sign Sign;
            public double Left, Right;
            public Task<(BuiltMesh[] levels, SignPrint[] prints)> Made;
        }

        public readonly GameObject root = new GameObject("trail signs");
        readonly SignFont _font;
        readonly IPropGround _ground;
        readonly ColliderFeed _feed;
        readonly double _size;
        readonly TrailGrading _grading;
        readonly ParkRuns _parks;
        readonly Func<double> _clock;
        readonly Queue<Sign> _waiting = new Queue<Sign>();
        /// <summary>the sign whose next step is due before the others get a turn</summary>
        Sign _half;
        Task<Plan> _planning;
        Plan _plan;
        Build _build;
        bool _shown = true;

        /// <param name="trees">the drawn trees near some signs, asked for off the main thread; null: not known</param>
        /// <param name="bowls">the ways into the bowls, asked for off the main thread; null: not known</param>
        /// <param name="clock">the time a frame's search goes by (ms); null: the real one</param>
        public TrailSigns(Features features, string slug, IPropGround ground, ColliderFeed feed,
            IEnumerable<(double x, double y, double r)> keepOut, TrailSignSwitch asked, TrailGrading grading = TrailGrading.NorthAmerica,
            Func<IEnumerable<TrailSignSite>, SignTrees> trees = null, Func<double> clock = null, Func<BowlWays> bowls = null)
        {
            _clock = clock ?? (() => Time.realtimeSinceStartupAsDouble * 1000);
            _ground = ground; _feed = feed; _size = asked.Size; _grading = grading;
            _parks = ParkRuns.Of(features);
            if (asked.Off) { _plan = new Plan(); return; }
            _font = SignLook.Font;
            var packed = features.TrailSigns;
            if (packed != null && packed.Problem == null && !asked.Rule) { _planning = Task.Run(() => Packed(packed)); return; }
            if (packed?.Problem != null) Debug.LogWarning($"the {slug} pack's trail signs {packed.Problem}: worked out here instead");
            var circles = keepOut.ToList();
            _planning = Task.Run(() => Make(features, slug, circles, trees, bowls));
        }

        /// <summary>every sign of the resort; asking before the plan is made waits for it</summary>
        public IReadOnlyList<Sign> Signs { get { Planned(true); return _plan.Signs; } }

        Plan Packed(TrailSignsBlock block)
        {
            var plan = new Plan();
            foreach (var (site, spot) in TrailSignPack.Read(block))
                plan.Signs.Add(new Sign
                {
                    Site = site, Kit = Look(site, spot.Heading), Spot = spot, Done = true,
                });
            return plan;
        }

        Plan Make(Features features, string slug, List<(double x, double y, double r)> keepOut,
            Func<IEnumerable<TrailSignSite>, SignTrees> trees, Func<BowlWays> bowls)
        {
            var sites = TrailSignSites.Of(features, bowls?.Invoke());
            var plan = new Plan
            {
                Place = new TrailSignPlace(features, slug, _ground, keepOut, trees?.Invoke(sites)),
            };
            foreach (var site in sites)
            {
                var sign = new Sign { Site = site, Kit = Look(site, site.Stations[0].Comes) };
                sign.Before.AddRange(plan.Signs.Where(o => o.Away(site.X, site.Y) < Neighbours));
                plan.Signs.Add(sign);
            }
            return plan;
        }

        TrailSignKit Look(TrailSignSite site, double heading) =>
            new TrailSignKit(site.Panels, heading, _font, _size, _grading, _parks);

        bool Planned(bool wait)
        {
            if (_plan != null) return true;
            if (!wait && !_planning.IsCompleted) return false;
            var planning = _planning;
            _plan = new Plan(); // a plan that failed is reported once, and the resort has no signs
            _plan = planning.GetAwaiter().GetResult();
            return true;
        }

        /// <summary>drawn, with their posts in the collider (default); false hides every sign and lets the board through</summary>
        public bool Visible
        {
            get => _shown;
            set
            {
                if (value == _shown) return;
                _shown = value;
                root.SetActive(value);
                if (!value) foreach (var s in Signs) SetSolid(s, false);
            }
        }

        /// <summary>
        /// each frame: one step of standing the signs near the streaming focus (fx, fy), posts near the rider (pack metres)
        /// </summary>
        public void Maintain(double fx, double fy, double rx, double ry)
        {
            if (!_shown || !Planned(false)) return;
            foreach (var s in _plan.Signs)
            {
                if (s.Drawn == null) continue;
                if (s.Away(fx, fy) > Gone) Free(s);
                else SetSolid(s, Geom2D.Length(rx - s.Spot.Value.X, ry - s.Spot.Value.Y) < PostNear);
            }
            if (_build != null) { if (_build.Made.IsCompleted) Finish(); return; }
            if (_waiting.Count == 0)
                foreach (var s in _plan.Signs.Where(s => Waits(s) && s.Away(fx, fy) < Near).OrderBy(s => s.Away(fx, fy)))
                    _waiting.Enqueue(s);
            var now = _half ?? (_waiting.Count > 0 ? _waiting.Dequeue() : null);
            _half = now != null && Next(now) ? now : null;
        }

        /// <summary>every sign near (x, y) at once, for a picture</summary>
        public void StandAll(double x, double y)
        {
            foreach (var s in Signs.Where(s => s.Away(x, y) < Near))
            {
                for (Sign first = null; first != s;) Stand(first = First(s));
                if (Waits(s)) Next(s);
                if (_build != null) Finish();
            }
        }

        /// <summary>may someone stop at (x, y), clear of every sign and of those who read it? Null: a sign near is not placed yet</summary>
        public bool? RoomAt(double x, double y)
        {
            if (!_shown) return true;
            if (!Planned(false)) return null;
            var near = _plan.Signs.Where(s => s.Away(x, y) < Neighbours).ToList();
            foreach (var s in near)
                if (s.Spot is TrailSignSpot at)
                {
                    double back = TrailSignSites.ReadFrom, ex = at.X - Math.Sin(at.Heading) * back, ey = at.Y - Math.Cos(at.Heading) * back;
                    if (Geom2D.Length(at.X - x, at.Y - y) < PeopleAway
                        || Geom2D.SegDist(x, y, at.X, at.Y, ex, ey) < PeopleAside) return false;
                }
            return near.All(s => s.Done) ? true : (bool?)null;
        }

        /// <summary>not placed yet, or stands on ground that may still get finer</summary>
        static bool Waits(Sign s) => !s.Done || (s.Spot != null && s.Res > 1);

        /// <summary>one step for `s`: a millisecond's search for its place, or its build once the ground at its posts is known. True: it is due another now</summary>
        bool Next(Sign s)
        {
            if (!s.Done)
            {
                var first = First(s);
                var step = _plan.Place.Step(first.Site, first.Kit.Wide, _clock, out var spot);
                if (step == TrailSignStep.Done) Placed(first, spot);
                return step == TrailSignStep.Looking || (step == TrailSignStep.Done && Waits(s));
            }
            if (!(s.Spot is TrailSignSpot at) || !Seat(s, at)) return false;
            var (kit, left, right) = (s.Kit, s.Left, s.Right);
            double top = Math.Max(left, right);
            _build = new Build
            {
                Sign = s, Left = left, Right = right, Made = Task.Run(() =>
                {
                    var prints = new List<SignPrint>();
                    var levels = BuiltDetail.Make(finest =>
                    {
                        var (mesh, print) = kit.Build(left - top, right - top, finest);
                        prints.Add(print);
                        return mesh;
                    });
                    return (levels, prints.ToArray());
                }),
            };
            return false;
        }

        Sign First(Sign s)
        {
            while (s.Before.FirstOrDefault(o => !o.Done && _plan.Place.Loaded(o.Site)) is Sign before) s = before;
            return s;
        }

        void Stand(Sign s)
        {
            if (!s.Done && _plan.Place.Find(s.Site, s.Kit.Wide, null, out var spot)) Placed(s, spot);
        }

        void Placed(Sign s, TrailSignSpot? spot)
        {
            (s.Done, s.Spot) = (true, spot);
            // further up a bend the reader faces another way, and the arrows with him
            if (!(s.Spot is TrailSignSpot found)) return;
            s.Site = _plan.Place.WithBowls(s.Site, found, site => Look(site, found.Heading).Wide);
            s.Kit = Look(s.Site, found.Heading);
        }

        /// <summary>take the ground at both posts from the finest terrain loaded; true when either moved</summary>
        bool Seat(Sign s, TrailSignSpot at)
        {
            var (lx, ly) = at.Across(-s.Kit.PostAside);
            var (rx, ry) = at.Across(s.Kit.PostAside);
            double left = _ground.Height(lx, ly), right = _ground.Height(rx, ry);
            if (double.IsNaN(left) || double.IsNaN(right)) return false;
            s.Res = Math.Max(_ground.FinestRes(lx, ly), _ground.FinestRes(rx, ry));
            if (Math.Abs(left - s.Left) < 0.01 && Math.Abs(right - s.Right) < 0.01) return false;
            (s.Left, s.Right) = (left, right);
            return true;
        }

        void Free(Sign s)
        {
            SetSolid(s, false);
            PropMaterial.Destroy(s.Drawn);
            s.Drawn = null;
            foreach (var old in s.Meshes) PropMaterial.Destroy(old);
            s.Meshes.Clear();
            (s.Left, s.Right, s.Res) = (double.NaN, double.NaN, double.PositiveInfinity);
        }

        /// <summary>the build that was running becomes the sign, in place of the one on coarser ground</summary>
        void Finish()
        {
            var b = _build;
            _build = null;
            var (levels, prints) = b.Made.GetAwaiter().GetResult();
            var (s, res) = (b.Sign, b.Sign.Res);
            if (s.Drawn != null) Free(s);
            (s.Left, s.Right, s.Res) = (b.Left, b.Right, res);
            var at = s.Spot.Value;
            var go = s.Drawn = new GameObject(s.Site.Id);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = WorldFrame.ToUnity(at.X, at.Y, Math.Max(b.Left, b.Right));
            go.transform.localRotation = Quaternion.Euler(0, WorldFrame.Yaw(at.Heading), 0);
            var meshes = BuiltLook.ToMeshes(levels, "trail sign");
            var drawn = BuiltLook.Show(go, meshes);
            s.Meshes.AddRange(meshes);
            s.Meshes.Add(SignLook.Letter(go, drawn, prints, "trail sign print"));
        }

        void SetSolid(Sign s, bool solid)
        {
            if (_feed == null || solid == s.Solid) return;
            s.Solid = solid;
            if (!solid) { _feed.Drop(s); return; }
            foreach (var (side, z) in new[] { (-1, s.Left), (1, s.Right) })
            {
                var (x, y) = s.Spot.Value.Across(side * s.Kit.PostAside);
                _feed.Cylinder(s, x, y, PostR, z - 1, z + PostHigh);
            }
        }
    }
}
