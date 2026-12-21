using System;
using System.Globalization;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTools
{
    /// <summary>
    /// What the ride scene draws round the snow, for a replay's stills (TS trailcheck and walkcheck shoot the game's own
    /// page): the rider at the replayed pose, its spray and the powder hold, each frame in RideScene.Ride's order, and the
    /// pack's trees settled round the camera before each still. No tree wells or tree snow: the replayed sim rides a
    /// session without them, and the drawn snow stays the ridden snow.
    /// </summary>
    sealed class ReplayDressing : IDisposable
    {
        /// <summary>the spray's seed: a fixed one so two runs write the same stills (the game's 0 is a fresh Random)</summary>
        const int SpraySeed = 1;

        readonly Camera _cam;
        readonly GameObject _root;
        readonly RiderView _view;
        readonly SnowVfx _vfx;
        readonly TreeRenderer _trees;
        readonly RideSession _session;
        /// <summary>the powder hold set for the shader on the last frame (0..1)</summary>
        double _hold;

        /// <param name="prints">the walk's bootprints: the view steps their gait and skates into them, as RideScene.BuildRider</param>
        public ReplayDressing(Camera cam, SkyRig sky, TerrainLod terrain, RideSession session, BootTrail prints = null)
        {
            _cam = cam;
            _session = session;
            _root = new GameObject("Replay rider");
            _view = new RiderView(_root.transform)
            {
                Bumps = new PackBumps(session.Ground), Ground = session.Ground, Steps = prints?.steps,
                FirstPerson = false, BoardStowed = false, // TS's shot camera is the detached free camera; never on a lift
            };
            if (prints != null) _view.OnPlant = p => prints.prints.Add(p, session.Rider.Sink);
            _vfx = SnowVfx.Create(sky, terrain.SurfaceHeight, SpraySeed);
            _trees = StillCapture.MakeTrees(session.Pack, cam);
        }

        /// <summary>after the sim's step: the body on the render pose, the spray from where it is drawn, the falling snow and
        /// the hold</summary>
        public void Frame(float dt, Sim.Input input)
        {
            var r = _session.Rider;
            r.ApplyRenderPose();
            try { _view.Update(r, dt, input.Tuck, input.Grab); }
            finally { r.RestoreSimPose(); }
            _vfx.Ride(r, _session.Pose.Position, dt);
            _vfx.Advance(dt);
            var h = _view.PowderHold;
            _hold = _view.Group.gameObject.activeSelf ? h.k : 0;
            SnowDeform.SetHold(h.x, h.y, h.fx, h.fy, _hold);
        }

        /// <summary>every tree cell in reach of the camera streamed and uploaded, before the still</summary>
        public void Settle() => StillCapture.SettleTrees(_trees, _cam);

        /// <summary>after the still: where the rider's root is in it and the viewport box its drawn body spans, the live
        /// spray, the hold and the trees drawn</summary>
        public string Report()
        {
            var v = _cam.WorldToViewportPoint(_view.Group.position);
            var (min, max) = BodySpan();
            long drawn = 0;
            foreach (long n in _trees.DrawnPerLod()) drawn += n;
            return string.Format(CultureInfo.InvariantCulture,
                "dressed: rider at viewport ({0:F3}, {1:F3}, {2:F2} m) spanning u {3:F3}..{4:F3} v {5:F3}..{6:F3}, "
                + "spray {7} live, hold {8:F2}, trees {9} live {10} drawn",
                v.x, v.y, v.z, min.x, max.x, min.y, max.y, LiveSpray(), _hold, _trees.LiveTrees, drawn);
        }

        /// <summary>
        /// the viewport box of the drawn body's world bounds, from the corners in front of the camera (none in front: an
        /// empty box at -1). A shot framed on the snow can leave the root just past an edge with the body still in the
        /// still: trailcheck's 02_mid_carve starts the camera 1.4 m right of the rider and moves it 1 m on the held steer.
        /// </summary>
        (Vector2 min, Vector2 max) BodySpan()
        {
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            foreach (var rend in _view.Group.GetComponentsInChildren<Renderer>())
            {
                if (!rend.enabled || !rend.gameObject.activeInHierarchy) continue; // drawn only
                var b = rend.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = _cam.WorldToViewportPoint(corner);
                    if (p.z <= 0) continue;
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
            }
            return min.x <= max.x ? (min, max) : (-Vector2.one, -Vector2.one);
        }

        /// <summary>the spray's particles still alive on its clock</summary>
        int LiveSpray()
        {
            var spray = _vfx.Spray;
            int n = 0;
            foreach (var rec in spray.Records)
                if (rec.Life > 0 && spray.Time - rec.Born < rec.Life) n++;
            return n;
        }

        public void Dispose()
        {
            SnowDeform.SetHold(0, 0, 0, 0, 0);
            _view.Destroy();
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_vfx.gameObject);
            Object.DestroyImmediate(_trees.gameObject);
        }
    }
}
