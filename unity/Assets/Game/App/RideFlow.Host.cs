using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.DualSense;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// RideFlow as the Unity side of <see cref="RideModes"/>: each host call is one call on the scene, the HUD, the pause
    /// menu, the replays, the yeti, the pad or the people. The modes are made here, with their Unity views.
    /// </summary>
    public sealed partial class RideFlow : IRideHost
    {
        /// <summary>the session as the modes see it</summary>
        sealed class SessionRide : IRide
        {
            readonly RideSession _session;

            public SessionRide(RideSession session) => _session = session;

            public Rider Rider => _session.Rider;
            public bool OnLift => _session.OnLift;
            public LiftRide Lift => _session.Lift;
            public void Place(double x, double y, double heading, bool groomed) => _session.Place(x, y, heading, groomed);
            public void Hold(double dt) => _session.Hold(dt);
            public void Halt() => _session.Steps.Halt();
            public event Action Stepped
            {
                add => _session.Steps.Stepped += value;
                remove => _session.Steps.Stepped -= value;
            }
            public double Alpha => _session.Steps.Alpha;
        }

        SessionRide _ride;

        IRide IRideHost.Session => Session == null ? null : _ride ??= new SessionRide(Session);

        IRide IRideHost.EnsureSession()
        {
            EnsureSession();
            return ((IRideHost)this).Session;
        }

        /// <summary>time trials can come on mid-ride, so a new trial starts under the bests' settings already picked</summary>
        TrialMode IRideHost.MakeTrial()
        {
            var made = new TrialMode(_resort.Slug,
                _courses ??= Courses.buildCourses(_resort.Pack.Features, ShippedContract.Value.Course),
                _resort.Start, _saves, OnTrialEvent, () => _scene.Driver.Tuck, _config.TrialRunUp,
                _scene.Trial != null ? new TrialView(_scene.Trial) : null, Debug.Log);
            SetTrialMode(made.Trial, RideSettings.From(_settings));
            made.Trial.Log = _replays.Inputs;
            return made;
        }

        OutrunMode IRideHost.MakeOutrun()
        {
            var session = EnsureSession();
            var lifts = (ILiftNetwork)_scene.Lifts ?? NoLifts.Instance;
            var sim = new Outrun(session.Ground, session.Pack.Features, _resort.Slug, lifts, _saves)
            {
                seed = OutrunSeed,
            };
            var chase = _scene.Chase != null ? _scene.Chase.Audio : null;
            return new OutrunMode(sim, new OutrunView(session.Ground, session.Colliders.Collider, _scene, _cam, chase), OnOutrunEvent,
                OutrunOptions, _config.EscapedCardAfter, Debug.Log, chase);
        }

        /// <summary>the trial's news: the HUD's panel (and a start's GO), a start's sound, then the rumble (TS's order)</summary>
        void OnTrialEvent(TrialEvent e, int candidates)
        {
            _hud.OnTrialEvent(e, candidates);
            if (e.kind == TrialEventKind.start) _scene.TrialStartCue();
            DualSenseService.Feedback.OnTrial(e);
        }

        void OnOutrunEvent(OutrunEvent e)
        {
            if (e.kind == OutrunEventKind.second) _hud.Toast(HudText.Second, HudText.SecondMs);
            DualSenseService.Feedback.OnOutrun(e);
        }

        OutrunConfig OutrunOptions() => RideSettings.From(_settings).Outrun;

        bool IRideHost.TimeTrialsSetting => _settings.on("timeTrials");

        StartPoint IRideHost.Start()
        {
            var s = _resort.Start;
            return SpawnPoint != null
                ? new StartPoint { X = SpawnPoint[0], Y = SpawnPoint[1], Heading = SpawnPoint[2] }
                : new StartPoint { X = s.X, Y = s.Y, Heading = Spawn.StartHeading(RunOptions.Current.H, s.Heading), Groomed = s.Groomed };
        }

        void IRideHost.SaveSpawn(double x, double y, double heading)
        {
            Spawn.Save(_saves, _resort.Slug, x, y, heading);
            ClearSpawnOptions(); // TS writes the drop-in over x, y and h in the URL
            SetSpawn(new[] { x, y, heading });
        }

        void IRideHost.Placed() => _scene.OnPlaced();
        void IRideHost.EndRun() => RunStats?.end();
        void IRideHost.CountRun(double dt) => RunStats.update(dt, Session.Rider, Session.OnLift);
        void IRideHost.YetiMoved() => _yeti?.egg.moved();
        void IRideHost.YetiEnd() => _yeti.egg.end();

        void IRideHost.YetiFrame(double dt, bool outrunRunning, bool onLift, bool live, bool frozen) =>
            _yeti.Frame(Session.Rider, dt, outrunRunning, onLift, live, frozen);

        bool IRideHost.Paused => Paused;
        void IRideHost.OpenPause() => OpenPause();
        void IRideHost.HidePause() => _pause.Hide();
        void IRideHost.HideOutrunCard() => _hud.HideOutrunCard();
        void IRideHost.OutrunToast(string text) => _hud.Toast(text, _config.OutrunToastMs);

        void IRideHost.FrameStart()
        {
            _replays.Restore(); // a replayed pose a frame left behind never reaches the sim
            _hud.restartRing.Update(null);
            // the HUD steps back behind the menu (TS body.paused)
            _hud.el.style.visibility = Paused ? Visibility.Hidden : Visibility.Visible;
        }

        void IRideHost.RestartRing(double? fill) => _hud.restartRing.Update(fill);
        void IRideHost.PadIdle() => DualSenseService.Feedback.Idle();
        void IRideHost.MutePad() => _controls?.MutePad();
        void IRideHost.CountFps(float dt) => CountFps(dt);

        bool IRideHost.LiftPicking => _lifts.Picking;
        void IRideHost.PickerKey(bool pressed) => _lifts.PickerKey(pressed);
        bool IRideHost.PickerFrame => _lifts.PickerFrame;
        bool IRideHost.Interact(bool pressed, bool outrunRunning) => _lifts.Interact(pressed, outrunRunning);
        bool IRideHost.Strap(bool board, bool interact, bool boost, bool outrunRunning) =>
            _lifts.Strap(board, interact, boost, outrunRunning);

        bool IRideHost.ViewerOpen => _replays.ViewerOpen;
        bool IRideHost.Rewinding => _replays.Rewinding;
        string IRideHost.ReplayBlocked(bool outrunRunning) => _replays.Blocked(outrunRunning);
        void IRideHost.OpenViewer()
        {
            _replays.OpenViewer();
            ReplayOpened?.Invoke();
        }
        void IRideHost.CloseViewer() => CloseReplay();
        void IRideHost.ViewerFrame(float dt) => ReplayFrame(dt, ReplayFlow.ReadKeys(Keyboard.current, Gamepad.current));
        bool IRideHost.RewindWanted(bool held, bool outrunRunning) => _replays.RewindWanted(held, outrunRunning);
        void IRideHost.StartRewind() => _replays.StartRewind();
        void IRideHost.RewindFrame(float dt) => RewindFrame(dt);
        bool IRideHost.LandRewind()
        {
            bool landed = _replays.Land();
            if (landed) _scene.ForgetSounds(); // he is on the snow again without having landed on it
            return landed;
        }

        void IRideHost.OpenMap() => MapPressed?.Invoke();
        void IRideHost.TogglePiste() => _scene.PisteLines = !_scene.PisteLines;
        void IRideHost.FeedPadLook(float dt) => FeedPadLook(dt);

        Sim.Input IRideHost.ReadInput() => _controls.Read();

        /// <summary>the hands of one sim step, or the tool's that drives the ride (<see cref="RideSteps.Reading"/>)</summary>
        void ReadStep(double share)
        {
            if (_controls == null) return;
            _controls.Step(share, Session.Rider);
            var input = _controls.Input;
            _hudStill?.Drive(input);
            _perf?.Drive(input);
            _pipeStills?.Drive(input, Session.Rider);
            _pumpStills?.Drive(input, Session.Rider);
            _mateStills?.Drive(input, Session.Rider, Crowd.Lines);
            _fpStills?.Drive(input);
        }

        void IRideHost.HudFrame(float dt) => HudFrame(dt);

        void IRideHost.FrameEnd(float dt)
        {
            _hudStill?.Frame(_hud, Metric, dt);
            WatchCameraCycle();
        }

        bool IRideHost.Detached => _scene.Detached;
        bool IRideHost.RopeVisible => _scene.RopeVisible;
        void IRideHost.FovBoost(float degrees) => _scene.FovBoost = degrees;
        double IRideHost.CameraTimeScale => _scene.Rig?.timeScale ?? 1;
        void IRideHost.Ride(double dt, Sim.Input input, bool interact) => _scene.Ride(dt, input, interact);
        void IRideHost.Held(double dt) => _scene.Held(dt);
        void IRideHost.FeedPad(double dt, bool riding) => FeedPad(dt, riding);
        void IRideHost.HoldPowder(bool held) => _scene.HoldPowder(held);
        void IRideHost.EndFrame(double dt) => _scene.EndFrame(dt);

        void IRideHost.CrowdFrame(double dt, bool live)
        {
            if (Crowd == null) return;
            var view = _cam.transform.forward;
            Crowd.Gentle = _modes.OnTheClock;
            Crowd.Step(dt, Session.Rider, view.x, view.z, live);
            _mates.Frame(dt, MatesIn(live), Replaying, Crowd.Riders);
            var tracks = _scene.Tracks;
            if (tracks == null) return;
            _crowdWriters.Clear();
            foreach (var g in Crowd.Riders)
                _crowdWriters.Add(new CrowdTrackWriter
                {
                    Key = g, X = g.X, Y = g.Y, Vx = g.Vx, Vy = g.Vy, Lean = g.Lean, Skis = g.Skis,
                    Riding = g.OnSnow,
                });
            if (!Replaying) _mates.AddWriters(_crowdWriters);
            tracks.LayCrowd(_crowdWriters, Session.Rider.X, Session.Rider.Y);
        }
        /// <summary>a trial from its start gate on, and Outrun, are the player's alone</summary>
        MateFrame MatesIn(bool live)
        {
            var trial = TrialsOn ? _modes.Trial : null;
            if (OutrunRunning || _modes.ModeOutrun != null || (trial != null && trial.state != TrialState.idle)) return MateFrame.Barred;
            return live ? MateFrame.Live : MateFrame.Aside;
        }

        readonly List<CrowdTrackWriter> _crowdWriters = new List<CrowdTrackWriter>();
        void IRideHost.MaintainPeople() => People.Maintain(Session.Rider.X, Session.Rider.Y);
    }
}
