using System;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride HUD's pieces that follow the rider and the camera (TS RideFrame.cameras' press meter and hudAndMap's key
    /// hints and horizon labels): the balance meter over the head, the corner key hints at 4 Hz with the
    /// once-a-session note about the new key layout, and the peak and town names.
    /// </summary>
    sealed class RideHud
    {
        /// <summary>the meter's bottom this far over the head (m)</summary>
        const float OverHead = 0.4f;
        /// <summary>in first person the meter sits low in the middle of the view (share of the HUD down from the top)</summary>
        const float FirstPersonY = 0.78f;

        readonly Hud _hud;
        readonly Settings _settings;
        readonly RideScene _scene;
        readonly Camera _cam;
        readonly RideHints _hints;
        readonly Sim.JumpAhead _ahead = new Sim.JumpAhead();
        /// <summary>the Rider HUD setting, and the saved word it was read from</summary>
        RiderHud _shows;
        string _saved;

        /// <summary>a made-up moment shown instead of the rider's own, for the stills (<see cref="GaugeStills"/>)</summary>
        public GaugePose Pose { get; set; }

        /// <summary>the session's start cleared Settings' key layout note (it shows once): save the settings</summary>
        public event Action KeysNoteShown;

        public RideHud(Hud hud, Settings settings, RideScene scene, Camera cam)
        {
            _hud = hud;
            _settings = settings;
            _scene = scene;
            _cam = cam;
            _hints = new RideHints(new KeyLabels(settings, k => k)); // TS #help's keys have no keycap style
        }

        /// <summary>a new session: its pack's horizon labels and lift signs (over the labels, as TS's 3D signs sit under its
        /// HTML labels), and the key layout note if the saved keys predate the defaults (TS Session start)</summary>
        public void Start(SnowboardAnywhere.Pack.PackReader pack, Func<double, double, double> ground)
        {
            _hud.SetHorizon(new HorizonLabels(pack, ground));
            var lifts = _scene.Lifts;
            _hud.SetLiftSigns(lifts == null ? null : new LiftSigns(lifts.All, l => ((LiftRuntime)l).feature.Name));
            if (!_hints.Start(_settings.on("keysNote"))) return;
            _settings["keysNote"] = false;
            KeysNoteShown?.Invoke();
        }

        /// <summary>after the ride frame (under a replay the overlay's Pressing false keeps the meter down, TS's `!plan.replay`)</summary>
        public void Frame(double dt, bool outrunRunning, bool eating, bool replaying)
        {
            var session = _scene.Session;
            if (session == null) return;
            var r = session.Rider;
            var lift = session.Lift;
            bool his = !(eating || replaying || _scene.Detached || lift != null && lift.riding);
            ReadShows();
            // for the setting and never the moment, so the view stays put as the gauge comes and goes
            _scene.GaugeRoom = RideGaugeState.Room(_shows == RiderHud.Full || Pose != null, _hud.el.layout.height);
            Speed(dt, r, session.Ground, his, outrunRunning);
            Balance(dt, Pose != null ? Pose.Balance : his ? BalanceReading.Of(r) : default);
            var state = new HintState
            {
                OnLift = lift != null && lift.riding, OutrunRunning = outrunRunning, OnFoot = r.IsOnFoot, OnGround = r.OnGround,
                LiftNearby = lift?.nearby != null,
                RailAhead = Sim.RailAim.Ahead(r), OnRail = r.Grinding && Sim.RailAim.Helps(r), Swings = Sim.Swing.On(r),
            };
            string hints = _hints.Tick(dt, MenuNav.lastWasPad, state);
            if (hints != null) _hud.Hints(hints);
            _hud.Signs(dt, _cam, _settings.on("showMarkers"), r.X, r.Y, lift != null && lift.canBoard ? lift.nearby : null);
            _hud.Labels(_cam, _settings.on("showLabels") && !_scene.Storm, _settings.metric);
        }

        void ReadShows()
        {
            string saved = _settings.str("riderHud");
            if (ReferenceEquals(saved, _saved)) return;
            _saved = saved;
            _shows = Sim.WireText.ParseOr(saved, RiderHud.Full);
        }

        /// <summary>
        /// the speed, and round it the gauge while `his` own hands ride; not for a park jump ahead in Outrun
        /// </summary>
        void Speed(double dt, Sim.Rider r, Sim.IGround ground, bool his, bool outrun)
        {
            if (Pose is GaugePose p) { _hud.speed.Update(dt, p.Speed, _settings.metric, p.Ahead, p.Now); return; }
            if (_shows == RiderHud.Off) { _hud.speed.Hide(); return; }
            bool gauge = his && _shows == RiderHud.Full;
            if (!gauge || outrun) _ahead.Clear();
            else _ahead.Look(r, _scene.ParkJumps, ground);
            _hud.speed.Update(dt, r.Speed, _settings.metric, _ahead, gauge ? RideReading.Of(r, ground.groundHeight(r.X, r.Y)) : default);
        }

        /// <summary>
        /// the balance meter over his head while his own hands ride; where the head is out of the view, and in first person, low in
        /// the middle, so there is never a balance to hold and no meter
        /// </summary>
        void Balance(double dt, in BalanceReading now)
        {
            var size = _hud.el.layout.size;
            var at = new Vector2(size.x * 0.5f, size.y * FirstPersonY);
            if ((now.On || _hud.balance.State.Visible) && _scene.Rig?.FirstPerson != true && _scene.Driver.Eye(out var eye))
            {
                var v = _cam.WorldToViewportPoint(eye + Vector3.up * OverHead);
                if (v.z > 0) at = new Vector2(v.x * size.x, (1 - v.y) * size.y);
            }
            _hud.balance.Update(dt, now, at, size);
        }
    }
}
