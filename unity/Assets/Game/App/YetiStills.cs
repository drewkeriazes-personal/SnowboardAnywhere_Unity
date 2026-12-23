using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-yetiStills &lt;dir&gt;`: the yeti as the game draws him, on the snow at the resort's start: his face, all of him, a
    /// chase and a far one, and sat with a mug, each in the sun and in shade, as `chase-sun.png`. Then his cost at chase
    /// distance, the frame's GPU time with him and without in turn, and the frame he first appears on, in `cost.txt`. Then it
    /// quits.
    /// </summary>
    sealed class YetiStills
    {
        /// <summary>s of posing before a still, so his face and hair have settled, at this many frames a second</summary>
        const float Before = 1.2f;
        const int Fps = 60;
        /// <summary>s in each window of the timing, and how often he comes and goes</summary>
        const double Window = 1.5;
        const int Rounds = 6;
        /// <summary>his speed in the chase (m/s), and the strides he takes in a second at it</summary>
        const float Speed = 9, Strides = 1.5f;
        const float Chase = 11;

        /// <summary>a still: how far the camera stands, its height over the snow, what it looks at (m up him), its field (deg)</summary>
        readonly struct Shot
        {
            public readonly string Name;
            public readonly float Away, Eye, At, Fov;
            public Shot(string name, float away, float eye, float at, float fov) => (Name, Away, Eye, At, Fov) = (name, away, eye, at, fov);
        }

        static readonly Shot[] Shots =
        {
            new Shot("face", 2.6f, 2.9f, 3.05f, 32), new Shot("rest", 2.6f, 2.9f, 3.05f, 32), new Shot("body", 7.5f, 1.7f, 2.2f, 50),
            new Shot("chase", Chase, 2.2f, 2.0f, 60), new Shot("mid", 26, 2.2f, 2.0f, 40), new Shot("far", 60, 2.2f, 2.0f, 30),
            new Shot("lodge", 4.2f, 1.7f, 1.3f, 40),
        };

        readonly string _dir;
        Dictionary<string, Material> _mats;
        MonsterView _yeti;
        GameObject _shade, _mug;
        readonly MonsterState _state = new MonsterState { mode = MonsterMode.trail, speed = Speed };

        YetiStills(string dir) { _dir = Path.GetFullPath(dir); }

        public static YetiStills FromOptions(GameOptions o) => o.YetiStills is string dir ? new YetiStills(dir) : null;

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            app.Rides.Pick(UI.Mode.free); // a rider to stand him by, still behind the menu
            app.Rides.Place();
            var ground = app.Scene.Session.Ground;
            var rider = app.Scene.Session.Rider;
            var toSun = -app.Scene.Sky.Sun.transform.forward;
            // he faces a little off the sun, so it models him
            double facing = Math.Atan2(toSun.x, toSun.z) + 0.6;
            (_state.x, _state.y, _state.heading) = (rider.X + 6 * Math.Sin(facing), rider.Y + 6 * Math.Cos(facing), facing);
            _state.z = ground.groundHeight(_state.x, _state.y);
            Look(app, Shots[0]);
            yield return PerfRun.Settle(app.Scene, new PerfRow());
            _mats = MonsterView.Materials();
            _yeti = new MonsterView(null, _mats, 1);
            YetiProps(toSun);
            foreach (bool sun in new[] { true, false })
                foreach (var shot in Shots)
                {
                    _shade.SetActive(!sun);
                    Look(app, shot);
                    for (int i = 0; i < Before * Fps; i++) yield return Pose(shot.Name, ground, 1f / Fps);
                    ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"{shot.Name}-{(sun ? "sun" : "shade")}.png"));
                    yield return null;
                }
            _shade.SetActive(false);
            _yeti.Destroy();
            yield return Cost(app, ground);
            foreach (var m in _mats.Values) UnityEngine.Object.Destroy(m);
            Application.Quit();
        }

        /// <summary>a caster that throws its shadow over him, unseen itself, and a stand-in for the room's mug</summary>
        void YetiProps(Vector3 toSun)
        {
            _shade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _shade.transform.localScale = new Vector3(12, 12, 1);
            _shade.transform.SetPositionAndRotation(At(2) + toSun * 14, Quaternion.LookRotation(toSun));
            _shade.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            _mug = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _mug.transform.SetParent(_yeti.MugHand, false);
            _mug.transform.localScale = new Vector3(0.17f, 0.12f, 0.17f); // a cylinder is 1 m across and 2 m high
        }

        Vector3 At(float up) => WorldFrame.ToUnity(_state.x, _state.y, _state.z + up);

        /// <summary>the eye camera in front of him, a little to the side, looking at him</summary>
        void Look(App app, Shot s)
        {
            double side = _state.heading - 0.45, x = _state.x + s.Away * Math.Sin(side), y = _state.y + s.Away * Math.Cos(side);
            double ground = app.Scene.Session.Ground.groundHeight(x, y), drop = _state.z + s.At - (ground + s.Eye);
            app.MenuFlow.HoldEye(new EyePose
            {
                id = s.Name, x = x, y = y, eye = s.Eye, fov = s.Fov, h = side * 180 / Math.PI + 180,
                pitch = Math.Atan2(drop, s.Away) * 180 / Math.PI,
            });
        }

        IEnumerator Pose(string shot, IGround ground, float dt)
        {
            yield return null;
            _mug.SetActive(shot == "lodge");
            if (shot == "lodge") _yeti.Lodge(LodgePose.Seated, At(0), Quaternion.Euler(0, WorldFrame.Yaw(_state.heading), 0), dt);
            else if (shot == "rest") _yeti.Lodge(LodgePose.Leaning, At(0), Quaternion.Euler(0, WorldFrame.Yaw(_state.heading), 0), dt);
            else Run(_yeti, ground, dt);
        }

        void Run(MonsterView view, IGround ground, float dt)
        {
            _state.phase = (_state.phase + Strides * dt) % 1;
            view.Chase(_state, ground, dt);
        }

        /// <summary>
        /// the same view with him and without, turn about so a drift in the card's clock falls on both; the difference of
        /// the medians is his. He comes and goes through <see cref="Monsters"/>, as in a ride
        /// </summary>
        IEnumerator Cost(App app, IGround ground)
        {
            Look(app, Shots.First(s => s.Name == "chase"));
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var monsters = new Monsters();
            var there = new List<MonsterState> { _state };
            var none = new List<MonsterState>();
            yield return PerfRun.Wait(3);
            var with = new List<double>();
            var without = new List<double>();
            var times = new FrameTiming[1];
            double first = 0;
            for (int round = 0; round < 2 * Rounds; round++)
            {
                bool shown = round % 2 == 1;
                double end = Time.realtimeSinceStartupAsDouble + Window;
                for (int frame = 0; Time.realtimeSinceStartupAsDouble < end; frame++)
                {
                    _state.phase = (_state.phase + Strides * Time.deltaTime) % 1;
                    monsters.Update(shown ? there : none, ground, Time.deltaTime);
                    yield return null;
                    if (round == 1 && frame < 5) first = Math.Max(first, Time.unscaledDeltaTime * 1000.0);
                    FrameTimingManager.CaptureFrameTimings();
                    // the first frames' times are still the last window's
                    if (frame > 8 && FrameTimingManager.GetLatestTimings(1, times) == 1 && times[0].gpuFrameTime > 0)
                        (shown ? with : without).Add(times[0].gpuFrameTime);
                }
            }
            monsters.Destroy();
            FrameStats on = FrameStats.Of(with), off = FrameStats.Of(without);
            var s = new StringBuilder();
            void Line(FormattableString l) => s.Append(l.ToString(CultureInfo.InvariantCulture)).Append('\n');
            Line($"{SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}, {QualitySettings.antiAliasing}x MSAA asked");
            Line($"GPU at {Chase} m: {on.median:F2} ms with him ({with.Count} frames), {off.median:F2} ms without ({without.Count})");
            Line($"the yeti: {on.median - off.median:F2} ms (budget 1.00)");
            Line($"the slowest of the first 5 frames he is drawn on: {first:F1} ms");
            File.WriteAllText(Path.Combine(_dir, "cost.txt"), s.ToString());
            Debug.Log("YetiStills: " + s);
        }
    }
}
