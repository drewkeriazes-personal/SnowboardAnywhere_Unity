using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The three locals on the ride (<see cref="People.Mates"/>): their frame beside the crowd's, then their bodies, their snow,
    /// their tracks, their sound and what they say.
    /// </summary>
    sealed class MateFlow
    {
        readonly RideSession _session;
        readonly RideScene _scene;
        readonly Camera _cam;
        readonly Hud _hud;
        readonly MateView _view;
        readonly MateSounds _sounds = new MateSounds();
        readonly MateSpray _spray = new MateSpray();

        public Mates Mates { get; }

        public MateFlow(RideSession session, CrowdLines lines, RideScene scene, Camera cam, Hud hud, uint seed)
        {
            _session = session;
            _scene = scene;
            _cam = cam;
            _hud = hud;
            Mates = new Mates(lines, session.Ground, session.RiderGround, session.Colliders.Collider, seed);
            _view = new MateView(session.Ground);
        }

        /// <summary>one frame; <paramref name="replaying"/>, the recording is on the snow and they are not</summary>
        public void Frame(double dt, MateFrame frame, bool replaying, IReadOnlyList<CrowdRider> crowd)
        {
            if (replaying || !Mates.Enabled) { _view.Hide(); return; }
            var (eye, view) = (_cam.transform.position, _cam.transform.forward);
            Mates.Step(dt, _session.Rider, view.x, view.z, frame, crowd);
            _view.Draw(Mates.Out, eye, (float)dt);
            _spray.Frame(Mates.Out, _scene.Spray, eye, (float)dt);
            foreach (var call in Mates.Calls) _hud.Toast(Line(call), HudText.TrickMs);
        }

        /// <summary>what writes their tracks, beside the crowd's</summary>
        public void AddWriters(List<CrowdTrackWriter> writers)
        {
            foreach (var m in Mates.Out)
                writers.Add(new CrowdTrackWriter
                {
                    Key = m, X = m.Body.X, Y = m.Body.Y, Vx = m.Body.Vx, Vy = m.Body.Vy, Lean = m.Body.Edge,
                    Riding = m.Body.OnGround && m.Body.Crashed <= 0 && m.Body.Speed > 0.5,
                });
        }

        public void Dispose() => _view.Destroy();

        public void Hear(WorldSound world) => _sounds.Step(Mates, world);

        static string Line(in MateCall call) => MateLooks.Person(call.By.Style.Who).Label + ": " + call.Say switch
        {
            MateSay.OnLeft => "On your left!",
            MateSay.OnRight => "On your right!",
            MateSay.Race => call.By.Style.Who switch
            {
                Mate.Heavy => "You won't catch me!",
                Mate.Playful => "Last one down buys!",
                _ => "Race you to the bottom!",
            },
            MateSay.Bailed => "Whoa! My bad!",
            MateSay.Sorry => "Hey! Watch it!",
            _ => "Ouch. That was all you.",
        };
    }
}
