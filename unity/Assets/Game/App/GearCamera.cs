using System;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The gear room's camera: the way in, the swing between stops on an arm round the rider, a breath of hand in it while it
    /// rests, a lean with the mouse, and the tour when nobody is at the menu. When is <see cref="GearDirector"/>'s, where is
    /// <see cref="GearShots"/>'s. With Reduce motion it stands still and cuts.
    /// </summary>
    sealed class GearCamera
    {
        /// <summary>the hand's sway: m, and deg of turn, at most; how often it changes its mind (Hz)</summary>
        const float SwayMoves = 0.006f, SwayTurns = 0.22f, SwayRate = 0.17f;
        /// <summary>m the eye goes with the mouse at the picture's edge, and s it takes</summary>
        const float LeanAcross = 0.05f, LeanUp = 0.025f, LeanLag = 0.5f;
        /// <summary>deg wider than the stop when the tour ends: it cuts to the stop and settles into it</summary>
        const float WakesWider = 3;
        /// <summary>s the lens lags the camera as it comes over the view</summary>
        const float LensLag = 0.2f;

        readonly CameraArm _arm;
        readonly GearTake[] _tour;
        readonly LocalScene _scene;
        readonly GoggleLens _lens;
        readonly Follow _through = new Follow(), _leanX = new Follow(), _leanY = new Follow();
        CameraView _goal;
        float _lensStrength = 1, _time;
        bool _goggles, _away;

        public Camera Camera { get; }
        public GearDirector Director { get; }
        /// <summary>Reduce motion: cuts, and nothing else of its own</summary>
        public bool Still { get; set; }
        /// <summary>the clock of the way in and the tour runs; off while the room is black, and in stills</summary>
        public bool Rolling { get; set; }
        /// <summary>where the mouse is from the picture's middle, -1..1 across and up</summary>
        public Vector2 Lean { private get; set; }

        /// <param name="on">an object of its own in the room</param>
        public GearCamera(GameObject on, int layer, LocalScene scene)
        {
            Camera = on.AddComponent<Camera>();
            Camera.enabled = false;
            Camera.cullingMask = 1 << layer;
            Camera.nearClipPlane = 0.05f;
            Camera.farClipPlane = 30;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Color.black;
            Camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            _lens = on.AddComponent<GoggleLens>();
            _arm = new CameraArm(GearShots.StandX(scene), GearShots.StandZ);
            _tour = GearShots.Tour(scene);
            _scene = scene;
            Director = new GearDirector(Array.ConvertAll(_tour, t => t.Seconds), Array.FindIndex(_tour, t => t.Name == GearShots.Clink));
        }

        /// <summary>the goggles' lens put on, by who knows which</summary>
        public void Wear(Action<GoggleLens> lens)
        {
            lens(_lens);
            _lensStrength = _lens.Strength;
        }

        /// <param name="goggles">seen through them</param>
        /// <returns>it is another view than before</returns>
        public bool Go(in CameraView to, bool goggles)
        {
            bool other = !to.Equals(_goal);
            (_goal, _goggles) = (to, goggles);
            if (Still && other) Snap();
            return other;
        }

        /// <summary>at the stop now</summary>
        public void Snap()
        {
            _arm.Snap(_goal);
            _through.Snap(_goggles ? 1 : 0);
            Place(_arm.View);
        }

        /// <summary>at the detail this visit opens on, on its way to the stop as soon as it is rolling</summary>
        public void Arrive()
        {
            if (Still) return;
            Director.Arrive();
            _arm.Snap(OnTheWayIn(0));
            Place(_arm.View);
        }

        /// <summary>a moment of the way in or of a shot of the tour, for a still</summary>
        public CameraView OnTheWayIn(float k) => GearShots.WayIn(_scene, _goal, k);
        public CameraView OnTour(int take, float along) => _tour[take].At(along);

        /// <param name="hold">no tour now</param>
        /// <param name="toast">the mugs are going up</param>
        public void Frame(float dt, bool hold, bool toast)
        {
            if (Rolling) Director.Frame(dt, hold || Still, toast);
            if (Director.Arriving) _arm.Carry(OnTheWayIn(Director.Arrived), Rolling ? dt : 0);
            else if (_away && !Director.Away) // back at once, not through the room
            {
                _arm.Snap(Still ? _goal : _goal.Wider(WakesWider));
                _through.Snap(_goggles ? 1 : 0);
            }
            else if (Director.Take < 0) _arm.Follow(_goal, dt);
            _away = Director.Away;
            if (Director.Take >= 0) _through.Snap(0);
            else _through.Spring(_goggles ? 1 : 0, LensLag, dt);
            _time += dt;
            _leanX.Spring(Still ? 0 : Mathf.Clamp(Lean.x, -1, 1), LeanLag, dt);
            _leanY.Spring(Still ? 0 : Mathf.Clamp(Lean.y, -1, 1), LeanLag, dt);
            Place(Director.Take >= 0 ? OnTour(Director.Take, Director.Along) : _arm.View);
        }

        static float Noise(float time, float row) => 2 * Mathf.PerlinNoise(time * SwayRate, row) - 1;

        public void Place(in CameraView v)
        {
            Vector3 eye = new Vector3(v.EyeX, v.EyeY, v.EyeZ), look = new Vector3(v.LookX, v.LookY, v.LookZ);
            var turn = Quaternion.LookRotation(look - eye);
            if (!Still && Rolling)
            {
                float lean = Director.Away ? 0 : 1;
                eye += turn * new Vector3(lean * LeanAcross * _leanX.x + SwayMoves * Noise(_time, 0.5f),
                    lean * LeanUp * _leanY.x + SwayMoves * Noise(_time, 7.5f), 0);
                turn = Quaternion.LookRotation(look - eye)
                    * Quaternion.Euler(SwayTurns * Noise(_time, 13.5f), SwayTurns * Noise(_time, 21.5f), 0);
            }
            Camera.transform.localPosition = eye;
            Camera.transform.localRotation = turn;
            Camera.fieldOfView = v.Fov;
            _lens.Strength = _lensStrength * _through.x; // the lens comes over the view as the camera swings to it
        }
    }
}
