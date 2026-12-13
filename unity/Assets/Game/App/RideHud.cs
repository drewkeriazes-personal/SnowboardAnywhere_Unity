using System;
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
        /// <summary>the hints redraw this often (s)</summary>
        const double HintsEvery = 0.25;
        /// <summary>how long the key layout note stays over the hints (s)</summary>
        const double NoteFor = 25;
        /// <summary>the meter's bottom this far over the head (m)</summary>
        const float OverHead = 0.4f;
        /// <summary>in first person the meter sits low in the middle of the view (share of the HUD down from the top)</summary>
        const float FirstPersonY = 0.78f;

        readonly Hud _hud;
        readonly Settings _settings;
        readonly RideScene _scene;
        readonly Camera _cam;
        readonly KeyLabels _keys;
        double _hintsIn, _noteLeft;
        string _note = "";

        /// <summary>the session's start cleared Settings' key layout note (it shows once): save the settings</summary>
        public event Action KeysNoteShown;

        public RideHud(Hud hud, Settings settings, RideScene scene, Camera cam)
        {
            _hud = hud;
            _settings = settings;
            _scene = scene;
            _cam = cam;
            _keys = new KeyLabels(settings, k => k); // TS #help's keys have no keycap style
        }

        /// <summary>a new session: its pack's horizon labels,
        /// and the key layout note if the saved keys predate the defaults (TS Session start)</summary>
        public void Start(SnowboardAnywhere.Pack.PackReader pack, Func<double, double, double> ground)
        {
            _hud.SetHorizon(new HorizonLabels(pack, ground));
            _hintsIn = 0;
            if (!_settings.on("keysNote")) return;
            _note = KeyHints.KeysNote;
            _noteLeft = NoteFor;
            _settings["keysNote"] = false;
            KeysNoteShown?.Invoke();
        }

        /// <summary>after the ride frame (under a replay the overlay's Pressing false keeps the meter down, TS's `!plan.replay`)</summary>
        public void Frame(double dt, bool outrunRunning, bool eating)
        {
            var session = _scene.Session;
            if (session == null) return;
            Press(session.Rider, eating);
            if (_note.Length > 0 && (_noteLeft -= dt) <= 0) _note = "";
            if ((_hintsIn -= dt) <= 0)
            {
                _hintsIn = HintsEvery;
                var r = session.Rider;
                var lift = session.Lift;
                var state = new HintState
                {
                    OnLift = lift != null && lift.riding, OutrunRunning = outrunRunning, OnFoot = r.IsOnFoot, OnGround = r.OnGround,
                    LiftNearby = lift?.nearby != null,
                };
                // the strap key has no handler yet, so the hints leave it out (docs/port-decisions.md register)
                _hud.Hints(KeyHints.WithNote(_note, KeyHints.Text(_keys, MenuNav.lastWasPad, state, strapKey: false)));
            }
            _hud.Labels(_cam, _settings.on("showLabels") && !_scene.Storm, _settings.metric);
        }

        /// <summary>the meter over the head while a press is held, not in free fly or the eat; it follows the head while it fades</summary>
        void Press(Sim.Rider r, bool eating)
        {
            var meter = _hud.pressMeter;
            bool on = r.Pressing && !_scene.Detached && !eating;
            var size = _hud.el.layout.size;
            Vector2? at = null;
            var rig = _scene.Rig;
            if (on && rig != null && rig.FirstPerson) at = new Vector2(size.x * 0.5f, size.y * FirstPersonY);
            else if ((on || meter.Visible) && _scene.Driver.Eye(out var eye))
            {
                var v = _cam.WorldToViewportPoint(eye + Vector3.up * OverHead);
                if (v.z > 0 && v.z <= _cam.farClipPlane) at = new Vector2(v.x * size.x, (1 - v.y) * size.y);
            }
            meter.Update(on && at != null, r.PressBalance, r.PressDir, at);
        }
    }
}
