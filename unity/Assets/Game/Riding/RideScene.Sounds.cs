using System;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The scene's sounds: the ride's follow the rider only on a frame that moved them, and rest on every other (the map, the
    /// menu, the lift picker, a paused replay, the free camera), so the last carve never plays on behind a screen.
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>the frame the ride sounds were last stepped in (LateFrame steps them on frames without an EndFrame)</summary>
        int _soundsFrame = -1;
        /// <summary>the last frame that moved the rider</summary>
        int _movedFrame = -1;
        /// <summary>the replay clock last shown</summary>
        double _heardAt = double.NaN;
        /// <summary>the sounds with a place on the mountain, and what makes them: the lifts, the lodges, the birds</summary>
        WorldSounds _world;
        readonly LiftSounds _liftSounds = new LiftSounds(new Rng(Rng.freshSeed()).next);
        LodgeSounds _lodgeSounds;
        Birds _birds;
        public WorldSound World => _world.Sound;

        /// <summary>asks for the other riders' sounds, each frame the world is heard; null for none (the ride flow has the crowd)</summary>
        public Action<WorldSound> HearOthers { get; set; }

        /// <summary>the ride sounds on the rider, the music, the chase sounds over it, the world's and the forest's sounds</summary>
        void BuildSound()
        {
            _riderSounds = new RiderSounds(Session.Rider);
            _sounds = Child<RideSounds>("Ride sounds");
            _sounds.sounds = _riderSounds;
            _sounds.HostDriven = true; // stepped by EndFrame or LateFrame, so they hear a hit before it is cleared
            _world = Child<WorldSounds>("World sounds");
            var pack = Session.Pack;
            _lodgeSounds = new LodgeSounds(pack.Features);
            _birds = new Birds(pack.CanopyAt, ShippedContract.Value.TreelineOf(pack.Meta), pack.Meta.LonLat, new Rng(Rng.freshSeed()).next);
            var music = new GameObject("Music", typeof(AudioSource));
            music.transform.SetParent(transform, false);
            _music = music.AddComponent<MusicPlayer>();
            _chase = Child<ChaseSounds>("Chase sounds");
            _chase.Init(_music);
            BuildForest();
        }

        /// <summary>the rider is somewhere else (a start, a rewind let go): the sounds start from there, with no landing on the way</summary>
        public void ForgetSounds() => _sounds.Audio.Placed(_riderSounds);

        /// <summary>-oldsnow and -groomed, live: the browser game's snow for the before and after, and which groomed snow plays</summary>
        void ApplyBoardSound()
        {
            var audio = _sounds.Audio;
            audio.Recorded = !_options.OldSnow;
            audio.Board.Groomed = Sim.WireText.ParseOr(_options.Groomed, GroomedSound.Corduroy);
        }

        /// <summary>this frame moved the rider: the sounds follow it</summary>
        void HearRider() => _movedFrame = Time.frameCount;

        /// <summary>a recorded moment is on the rider: heard only while the replay clock <paramref name="at"/> runs</summary>
        void HearReplay(double at)
        {
            if (!double.IsNaN(at) && at != _heardAt) HearRider();
            _heardAt = at;
        }

        /// <summary>one step of the ride sounds: on the rider if this frame moved them, else at rest</summary>
        void StepSounds(double dt)
        {
            _soundsFrame = Time.frameCount;
            if (_movedFrame == Time.frameCount) _sounds.Step(dt);
            else _sounds.Rest(dt);
        }

        /// <summary>
        /// The sounds after every Update: behind the pause menu the effects are off and the music at 0.3 (TS PausedState's
        /// duck); on the main menu the effects are off too, the lift's and the chase's tails with them.
        /// </summary>
        void SoundFrame(RideView view, double dt)
        {
            using var mark = FrameMarks.Of("ride sounds");
            if (_soundsFrame != Time.frameCount) StepSounds(dt);
            HearWorld(view, dt);
            _music.Paused = view == RideView.Paused || view == RideView.Room;
            _sounds.Paused = _music.Paused || view == RideView.Menu;
        }

        /// <summary>
        /// the world round the rider, on the frames the ride's sounds follow him and not behind the map: every screen that rests
        /// the ride's sounds rests these
        /// </summary>
        void HearWorld(RideView view, double dt)
        {
            if (_movedFrame != Time.frameCount || view == RideView.Held) { World.Rest(); return; }
            double sun = Sky.TrueSunElevation, storm = DaySnow.Storm(_cover);
            if (_lifts != null) _liftSounds.Step(_lifts, Session.OnLift ? Session.Lift.lift : null, World);
            _lodgeSounds.Step(sun, storm, World);
            _birds.Step(dt, sun, storm, World);
            HearOthers?.Invoke(World);
            World.Step();
        }

        /// <summary>
        /// The end of a ride frame, after the mode's (TS RideFrame.update): the ride sounds hear this frame's hits, then the
        /// hits are cleared, so a frame without a step (paused, the map, held) hears none.
        /// </summary>
        public void EndFrame(double dt)
        {
            _riderSounds.listenerCanopy = Trees.Canopy;
            StepSounds(dt);
            var r = Session.Rider;
            r.LastHit = ""; r.HitSpeed = 0;
        }

        /// <summary>the chase's and the world's listener at the camera, once every camera (the ride's, the eat's) has moved</summary>
        public void ListenFromCamera()
        {
            if (_chase == null) return; // before the sounds are built
            var cam = _cam.transform;
            var (at, forward, up) = (WorldFrame.ToPack(cam.position), WorldFrame.DirToPack(cam.forward), WorldFrame.DirToPack(cam.up));
            _chase.Listen(at, forward, up);
            World.Listen(new Ear(new V3(at), new V3(forward), new V3(up)));
        }
    }
}
