using System;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride HUD's pieces that follow the rider and the camera (TS RideFrame.cameras' press meter and hudAndMap's key
    /// hints and horizon labels): the press balance meter over the head, the corner key hints at 4 Hz with the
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
            Meters(r, eating);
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

        /// <summary>
        /// the press meter while a press is held and the rail's while grinding, which carries a press held there too; a press
        /// that keeps its own balance on a rail (Grind.OneMeter false) stacks on top. The gauge round the speed stands in for the rail's
        /// </summary>
        void Meters(Sim.Rider r, bool eating)
        {
            bool shown = !_scene.Detached && !eating;
            bool rail = shown && r.Grinding && r.GrindTune.Cue > 0 && _hud.speed.Moment != Moment.Rail;
            Meter(_hud.railMeter, rail, r.Rail.Balance, Sim.Grind.LoadedSide(r), 0, Sim.Grind.Haste(r));
            Meter(_hud.pressMeter, shown && r.Pressing && !Sim.Grind.OneMeter(r), r.PressBalance, r.PressDir, rail ? _hud.railMeter.Height : 0);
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

        /// <summary>a balance meter over the head, `lift` px higher; it follows the head while it fades</summary>
        void Meter(PressMeter meter, bool on, double balance, double dir, float lift, double haste = 1)
        {
            var size = _hud.el.layout.size;
            Vector2? at = null;
            var rig = _scene.Rig;
            if (on && rig != null && rig.FirstPerson) at = new Vector2(size.x * 0.5f, size.y * FirstPersonY);
            else if ((on || meter.Visible) && _scene.Driver.Eye(out var eye))
            {
                var v = _cam.WorldToViewportPoint(eye + Vector3.up * OverHead);
                if (v.z > 0 && v.z <= _cam.farClipPlane) at = new Vector2(v.x * size.x, (1 - v.y) * size.y);
            }
            if (at is Vector2 p) at = new Vector2(p.x, p.y - lift);
            meter.Update(on && at != null, balance, dir, at, haste);
        }
    }
}
