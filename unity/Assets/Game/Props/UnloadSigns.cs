using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The unload signs at the top of every chairlift: where is <see cref="UnloadSignSites"/>', the look <see cref="UnloadSignKit"/>'s.
    /// One lift a frame is looked at. Its signs stand once the lift is shown and the snow under them is loaded, again when the
    /// lift is rebuilt or finer ground moves their foot, and go when far. Lifts share the meshes. Posts and masts are solid near the
    /// rider; a tower already is.
    /// </summary>
    public sealed class UnloadSigns
    {
        /// <summary>stood within Near of the streaming focus and freed past Gone; posts are solid within PostNear (m)</summary>
        const double Near = 800, Gone = 1000, PostNear = 200;
        const double PostR = 0.1, PostHigh = 2.2;
        /// <summary>masts come in steps of height, the rest of it in the snow, so lifts share them (m)</summary>
        const double DropStep = 0.5;

        public sealed class Sign
        {
            public UnloadSignSpot Spot;
            public GameObject Drawn;
            public bool Solid;
            /// <summary>the snow it was built on (pack metres), and the terrain that came from</summary>
            public double Ground = double.NaN, Res = double.PositiveInfinity;
        }

        public sealed class Top
        {
            public LiftRuntime Lift;
            public IReadOnlyList<Sign> Signs = Array.Empty<Sign>();
            /// <summary>the towers its signs were placed by: a rebuilt lift has a new list</summary>
            internal List<double[]> Towers;
        }

        sealed class Look
        {
            public Mesh[] Levels;
            public SignPrint[] Prints;
            public Mesh Print;
        }

        public readonly GameObject Root = new GameObject("unload signs");
        readonly List<Top> _tops;
        readonly Func<int, bool> _shown;
        readonly IReadOnlyList<LiftRuntime> _lifts;
        readonly IPropGround _ground;
        readonly ColliderFeed _feed;
        readonly UnloadSignKit _kit;
        readonly Dictionary<(UnloadSignMount mount, double drop), Look> _looks =
            new Dictionary<(UnloadSignMount mount, double drop), Look>();
        int _turn;

        /// <param name="shown">is lift i of `lifts` drawn yet? Null: all are</param>
        public UnloadSigns(IReadOnlyList<LiftRuntime> lifts, Func<int, bool> shown, IPropGround ground, ColliderFeed feed,
            TrailGrading grading)
        {
            (_lifts, _shown, _ground, _feed) = (lifts, shown ?? (_ => true), ground, feed);
            _tops = lifts.Select(l => new Top { Lift = l }).ToList();
            _kit = new UnloadSignKit(SignLook.Font, grading);
        }

        /// <summary>every lift with the signs it has so far</summary>
        public IReadOnlyList<Top> Tops => _tops;

        /// <summary>each frame: one lift near the streaming focus (fx, fy), posts near the rider (pack metres)</summary>
        public void Maintain(double fx, double fy, double rx, double ry)
        {
            if (_tops.Count == 0) return;
            foreach (var top in _tops)
            {
                bool gone = Away(top, fx, fy) > Gone;
                foreach (var s in top.Signs)
                {
                    if (s.Drawn == null) continue;
                    if (gone) Free(s); else SetSolid(s, Geom2D.Length(rx - s.Spot.X, ry - s.Spot.Y) < PostNear);
                }
            }
            _turn = (_turn + 1) % _tops.Count;
            Stand(_turn, fx, fy);
        }

        /// <summary>every sign near (x, y) at once, for a picture</summary>
        public void StandAll(double x, double y)
        {
            for (int i = 0; i < _tops.Count; i++) Stand(i, x, y);
        }

        static double Away(Top top, double x, double y) => Geom2D.Length(x - top.Lift.top[0], y - top.Lift.top[1]);

        void Stand(int i, double x, double y)
        {
            var top = _tops[i];
            if (!_shown(i) || Away(top, x, y) > Near) return;
            if (top.Towers != top.Lift.towers)
            {
                foreach (var s in top.Signs) Free(s);
                top.Towers = top.Lift.towers;
                top.Signs = UnloadSignSites.Of(top.Lift, _lifts).Select(spot => new Sign { Spot = spot }).ToList();
            }
            foreach (var s in top.Signs) Seat(s);
        }

        /// <summary>build a sign that is not up yet, or whose foot finer ground has moved</summary>
        void Seat(Sign s)
        {
            if (s.Drawn != null && (!s.Spot.OnSnow || s.Res <= 1)) return;
            double ground = 0;
            if (s.Spot.OnSnow)
            {
                ground = _ground.Height(s.Spot.X, s.Spot.Y);
                if (double.IsNaN(ground)) return;
                double res = _ground.FinestRes(s.Spot.X, s.Spot.Y);
                bool moved = !(Math.Abs(ground - s.Ground) < 0.01);
                if (s.Drawn != null && !moved) { s.Res = res; return; }
                Free(s);
                (s.Ground, s.Res) = (ground, res);
            }
            bool post = s.Spot.Mount == UnloadSignMount.Post, mast = s.Spot.Mount == UnloadSignMount.Mast;
            var look = LookOf(s.Spot.Mount, mast ? Math.Ceiling((s.Spot.Cable - ground) / DropStep) * DropStep : 0);
            var go = s.Drawn = new GameObject($"unload sign {s.Spot.Mount}");
            go.transform.SetParent(Root.transform, false);
            go.transform.localPosition = WorldFrame.ToUnity(s.Spot.X, s.Spot.Y, post ? ground : s.Spot.Cable);
            go.transform.localRotation = Quaternion.Euler(0, WorldFrame.Yaw(s.Spot.Heading), 0);
            SignLook.Letter(go, BuiltLook.Show(go, look.Levels), look.Prints, look.Print);
        }

        Look LookOf(UnloadSignMount mount, double drop)
        {
            if (_looks.TryGetValue((mount, drop), out var look)) return look;
            var prints = new List<SignPrint>();
            var levels = BuiltDetail.Make(finest =>
            {
                var (mesh, print) = _kit.Build(mount, drop, finest);
                prints.Add(print);
                return mesh;
            });
            return _looks[(mount, drop)] = new Look
            {
                Levels = BuiltLook.ToMeshes(levels, "unload sign"), Prints = prints.ToArray(),
                Print = SignLook.ToMesh(prints[0], "unload sign print"),
            };
        }

        /// <summary>its meshes stay: other lifts use them</summary>
        void Free(Sign s)
        {
            if (s.Drawn == null) return;
            SetSolid(s, false);
            PropMaterial.Destroy(s.Drawn);
            s.Drawn = null;
            (s.Ground, s.Res) = (double.NaN, double.PositiveInfinity);
        }

        void SetSolid(Sign s, bool solid)
        {
            if (_feed == null || !s.Spot.OnSnow || solid == s.Solid) return;
            s.Solid = solid;
            if (solid) _feed.Cylinder(s, s.Spot.X, s.Spot.Y, PostR, s.Ground - 1, s.Ground + PostHigh); else _feed.Drop(s);
        }
    }
}
