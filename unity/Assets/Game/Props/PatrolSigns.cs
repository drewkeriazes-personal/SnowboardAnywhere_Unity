using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The handwritten patrol signs: which, where and saying what is <see cref="PatrolPlan"/>'s, the look
    /// <see cref="PatrolSignKit"/>'s, both worked out on a worker: the plan when <see cref="StartPlan"/> asks for it, a sign's meshes when
    /// it is to stand. One a frame at most is stood, near the streaming focus once the snow under it is loaded and the trail signs round
    /// it have their places, moved when finer ground comes in, and freed when far. Not solid: bamboo gives.
    /// </summary>
    public sealed class PatrolSigns
    {
        /// <summary>stood within Near of the streaming focus and freed past Gone (m)</summary>
        const double Near = 800, Gone = 1000;
        /// <summary>people keep this far from a sign, and this far off the last metres it is read from (m)</summary>
        const double PeopleAway = 4, PeopleAside = 2, ReadFrom = 15;

        public sealed class Sign
        {
            public PatrolSign Plan;
            public GameObject Drawn;
            /// <summary>a trail sign got the place first</summary>
            public bool Taken;
            /// <summary>its meshes on their way, let go once they are drawn: a resort's signs are 7 MB</summary>
            internal Task<(BuiltMesh[] levels, SignPrint[] prints)> Made;
            internal double Res = double.PositiveInfinity;
            internal readonly List<Mesh> Meshes = new List<Mesh>();
            internal double Away(double x, double y) => Geom2D.Length(x - Plan.Spot.X, y - Plan.Spot.Y);
        }

        public readonly GameObject Root = new GameObject("patrol signs");
        readonly IPropGround _ground;
        readonly Func<double, double, bool?> _room;
        readonly SignFont _font;
        Func<IReadOnlyList<PatrolSign>> _plan;
        Task<Sign[]> _planning;
        Sign[] _signs;
        int _turn;

        /// <param name="plan">asked for on a worker by <see cref="StartPlan"/>; null from it: this resort has none</param>
        /// <param name="room">is (x, y) clear of the trail signs? null: not known yet</param>
        public PatrolSigns(Func<IReadOnlyList<PatrolSign>> plan, IPropGround ground, SignFont font, Func<double, double, bool?> room)
        {
            (_plan, _ground, _font, _room) = (plan, ground, font, room);
        }

        /// <summary>
        /// have the signs planned, if they are not yet: seconds of a worker, so not while the resort loads, which it would hold up
        /// </summary>
        public void StartPlan()
        {
            if (!(_plan is Func<IReadOnlyList<PatrolSign>> plan)) return;
            _plan = null;
            _planning = Task.Run(() => plan()?.Select(s => new Sign { Plan = s }).ToArray() ?? Array.Empty<Sign>());
        }

        static (BuiltMesh[] levels, SignPrint[] prints) Make(PatrolSign plan, SignFont font)
        {
            var prints = new List<SignPrint>();
            var levels = BuiltDetail.Make(finest =>
            {
                var (mesh, print) = PatrolSignKit.Build(plan, font, finest);
                prints.Add(print);
                return mesh;
            });
            return (levels, prints.ToArray());
        }

        /// <summary>every sign of the resort; asking before the plan is made waits for it</summary>
        public IReadOnlyList<Sign> Signs { get { Planned(true); return _signs; } }

        bool Planned(bool wait)
        {
            if (_signs != null) return true;
            if (wait) StartPlan();
            if (_planning == null || (!wait && !_planning.IsCompleted)) return false;
            var planning = _planning;
            (_signs, _planning) = (Array.Empty<Sign>(), null); // a plan that failed is reported once, and the resort has no signs
            _signs = planning.GetAwaiter().GetResult();
            return true;
        }

        /// <summary>each frame: one sign near the streaming focus (pack metres)</summary>
        public void Maintain(double fx, double fy)
        {
            if (!Planned(false) || _signs.Length == 0) return;
            _turn = (_turn + 1) % _signs.Length;
            var s = _signs[_turn];
            double away = s.Away(fx, fy);
            if (away > Gone) Free(s); else if (away < Near) Seat(s, false);
        }

        /// <summary>every sign near (x, y) at once, for a picture</summary>
        public void StandAll(double x, double y)
        {
            foreach (var s in Signs.Where(s => s.Away(x, y) < Near)) Seat(s, true);
        }

        /// <summary>may someone stop at (x, y), clear of every sign and of those who read it? Null: they are not planned yet</summary>
        public bool? RoomAt(double x, double y)
        {
            if (!Planned(false)) return null;
            foreach (var s in _signs.Where(s => !s.Taken && s.Away(x, y) < PeopleAway + ReadFrom))
            {
                var at = s.Plan.Spot;
                double ex = at.X - Math.Sin(at.Heading) * ReadFrom, ey = at.Y - Math.Cos(at.Heading) * ReadFrom;
                if (s.Away(x, y) < PeopleAway || Geom2D.SegDist(x, y, at.X, at.Y, ex, ey) < PeopleAside) return false;
            }
            return true;
        }

        /// <summary>stand a sign that is not up yet once its meshes are made (or wait for them), or move it to finer ground</summary>
        void Seat(Sign s, bool wait)
        {
            if (s.Taken || (s.Drawn != null && s.Res <= 1)) return;
            var at = s.Plan.Spot;
            double ground = _ground.Height(at.X, at.Y);
            if (double.IsNaN(ground)) return;
            if (s.Drawn == null)
            {
                bool? room = _room(at.X, at.Y);
                s.Taken = room == false;
                if (room != true) return;
                s.Made ??= Task.Run(() => Make(s.Plan, _font));
                if (!wait && !s.Made.IsCompleted) return;
                Draw(s);
            }
            s.Res = _ground.FinestRes(at.X, at.Y);
            s.Drawn.transform.localPosition = WorldFrame.ToUnity(at.X, at.Y, ground);
        }

        void Draw(Sign s)
        {
            var (levels, prints) = s.Made.GetAwaiter().GetResult();
            s.Made = null;
            var go = s.Drawn = new GameObject(s.Plan.Id);
            go.transform.SetParent(Root.transform, false);
            go.transform.localRotation = Quaternion.Euler(0, WorldFrame.Yaw(s.Plan.Spot.Heading), 0);
            var meshes = BuiltLook.ToMeshes(levels, "patrol sign");
            var drawn = BuiltLook.Show(go, meshes);
            s.Meshes.AddRange(meshes);
            s.Meshes.Add(SignLook.Letter(go, drawn, prints, "patrol sign print"));
        }

        static void Free(Sign s)
        {
            s.Made = null;
            if (s.Drawn == null) return;
            PropMaterial.Destroy(s.Drawn);
            s.Drawn = null;
            foreach (var old in s.Meshes) PropMaterial.Destroy(old);
            s.Meshes.Clear();
            s.Res = double.PositiveInfinity;
        }
    }
}
