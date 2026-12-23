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
    /// `-yetiStills &lt;dir&gt;`: the yeti as the game draws him, on the snow in the sun nearest the resort's start: his face,
    /// all of him, a chase and a far one, and sat with a mug, each in the sun and in shade, as `chase-sun.png`. Then his cost
    /// at chase distance, the frame's GPU time with him and without in turn, and the frame he first appears on, in
    /// `cost.txt`. Then it quits, with exit code 1 when no spot has the sun, it made
    /// no difference to a still, or he throws no shadow.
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
        /// <summary>m from the start to look for the sun in, and between the spots tried</summary>
        const double Search = 1500, SearchStep = 25;
        /// <summary>how much brighter the middle of a sunlit still is than its shaded one, at least</summary>
        const float Brighter = 1.15f;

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
        Material _mugMat;
        readonly StringBuilder _report = new StringBuilder();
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
            // the first look sends the menu away, and its backdrop's hour with it: only then is the sun the one he is drawn in
            (_state.x, _state.y, _state.z) = (rider.X, rider.Y, ground.groundHeight(rider.X, rider.Y));
            Look(app, Shots[0], Side);
            yield return null;
            var toSun = -app.Scene.Sky.Sun.transform.forward;
            // he faces a little off the sun, so it models him
            double facing = Math.Atan2(toSun.x, toSun.z) + 0.6;
            _state.heading = facing;
            bool ok = false;
            foreach (var (x, y) in Rings(rider.X + 6 * Math.Sin(facing), rider.Y + 6 * Math.Cos(facing)))
            {
                if (!HillClear(ground, x, y, toSun)) continue;
                // the fine snow and the trees round the spot stream in once the camera is there
                (_state.x, _state.y, _state.z) = (x, y, ground.groundHeight(x, y));
                Look(app, Shots[0], Side);
                app.Scene.Session.Trees.Stream(x, y);
                yield return PerfRun.Settle(app.Scene, new PerfRow());
                _state.z = ground.groundHeight(x, y);
                if (ok = HillClear(ground, x, y, toSun) && TreesClear(app, toSun)) break;
            }
            Line($"stood at {_state.x:F0}, {_state.y:F0}, the sun {Math.Asin(toSun.y) * 180 / Math.PI:F0} deg up");
            if (!ok) Line($"NO SUN within {Search} m of the start: set -time to an hour that has it");
            _mats = MonsterView.Materials();
            _yeti = new MonsterView(null, _mats, 1);
            YetiProps(toSun);
            foreach (var shot in Shots)
            {
                var light = new float[2];
                for (int shaded = 0; shaded < 2; shaded++)
                {
                    _shade.SetActive(shaded == 1);
                    Look(app, shot, Side);
                    for (int i = 0; i < Before * Fps; i++) yield return Pose(shot.Name, ground, 1f / Fps);
                    yield return new WaitForEndOfFrame();
                    light[shaded] = Save($"{shot.Name}-{(shaded == 0 ? "sun" : "shade")}.png");
                }
                Line($"{shot.Name}: {light[0]:F3} in the sun, {light[1]:F3} in shade");
                if (shot.Away > Chase || light[0] > Brighter * light[1]) continue; // farther off he is too little of the middle
                Line($"{shot.Name}: THE SUN MADE NO DIFFERENCE");
                ok = false;
            }
            _shade.SetActive(false);
            yield return Shadow(app, ground, toSun, casts => ok &= casts);
            _yeti.Destroy();
            yield return Cost(app, ground);
            foreach (var m in _mats.Values) UnityEngine.Object.Destroy(m);
            UnityEngine.Object.Destroy(_mugMat);
            File.WriteAllText(Path.Combine(_dir, "cost.txt"), _report.ToString());
            Debug.Log("YetiStills: " + _report);
            Application.Quit(ok ? 0 : 1);
        }

        void Line(FormattableString l) => _report.Append(l.ToString(CultureInfo.InvariantCulture)).Append('\n');

        /// <summary>the spots to try, from the nearest out</summary>
        static IEnumerable<(double x, double y)> Rings(double x, double y)
        {
            yield return (x, y);
            for (double away = SearchStep; away <= Search; away += SearchStep)
                for (int k = 0; k < 12; k++)
                {
                    double a = k * Math.PI / 6;
                    yield return (x + away * Math.Sin(a), y + away * Math.Cos(a));
                }
        }

        /// <summary>no hill between him, from his shins to his raised hands, and the sun; and the snow under him well lit, no cliff</summary>
        static bool HillClear(IGround ground, double x, double y, Vector3 toSun)
        {
            double z = ground.groundHeight(x, y);
            var up = WorldFrame.Dir(ground.groundNormal(x, y));
            if (double.IsNaN(z) || up.y < 0.9f || Vector3.Dot(up, toSun) < 0.3f) return false;
            for (double s = 2; s < 6000; s *= 1.08)
            {
                double h = ground.groundHeight(x + toSun.x * s, y + toSun.z * s);
                if (h > z + 0.5 + toSun.y * s) return false; // NaN, off the pack, hides nothing
            }
            return true;
        }

        /// <summary>no tree near his line to the sun, its crown allowed for, or between him and the chase camera</summary>
        bool TreesClear(App app, Vector3 toSun)
        {
            const double line = 90, crown = 3;
            var solid = app.Scene.Session.Colliders.Collider;
            double x = _state.x, y = _state.y, z = _state.z + 1.5, side = Side;
            return solid.segmentHit(x, y, z, x + toSun.x * line, y + toSun.z * line, z + toSun.y * line, crown) >= 1
                && solid.segmentHit(x, y, z, x + Chase * Math.Sin(side), y + Chase * Math.Cos(side), z, 1) >= 1;
        }

        /// <summary>
        /// that he throws a shadow: the snow where his chest's falls, seen from beside the sun, with him there and without
        /// </summary>
        IEnumerator Shadow(App app, IGround ground, Vector3 toSun, Action<bool> done)
        {
            const float chest = 2.4f;
            var spot = At(chest);
            for (int i = 0; i < 200 && spot.y > GroundY(ground, spot); i++) spot -= toSun * 0.1f;
            Look(app, new Shot("shadow", 9, 3, 1, 60), Math.Atan2(toSun.x, toSun.z) + Math.PI / 2);
            yield return PerfRun.Settle(app.Scene, new PerfRow());
            var light = new float[2];
            for (int gone = 0; gone < 2; gone++)
            {
                _yeti.visible = gone == 0;
                for (int i = 0; i < 20; i++) yield return Pose("shadow", ground, 1f / Fps);
                yield return new WaitForEndOfFrame();
                light[gone] = Save(gone == 0 ? "shadow.png" : "shadow-without.png",
                    Camera.main.WorldToViewportPoint(spot));
            }
            Line($"the snow in his shadow: {light[0]:F3} with him, {light[1]:F3} without");
            bool casts = light[1] > Brighter * light[0];
            if (!casts) Line($"HE THROWS NO SHADOW");
            done(casts);
        }

        static float GroundY(IGround ground, Vector3 w)
        {
            var (x, y, _) = WorldFrame.ToPack(w);
            return WorldFrame.ToUnity(x, y, ground.groundHeight(x, y)).y;
        }

        /// <summary>the frame as drawn into the folder; how bright its middle is, or a patch of it at `at` (0..1)</summary>
        float Save(string name, Vector3? at = null)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name), shot.EncodeToPNG());
            int w = shot.width, h = shot.height;
            var box = new RectInt(w * 2 / 5, h / 4, w / 5, h / 2);
            if (at is { } p)
                box = new RectInt(Mathf.Clamp((int)(p.x * w) - 10, 0, w - 20), Mathf.Clamp((int)(p.y * h) - 5, 0, h - 10), 20, 10);
            float light = shot.GetPixels(box.x, box.y, box.width, box.height).Average(c => c.grayscale);
            UnityEngine.Object.Destroy(shot);
            return light;
        }

        /// <summary>a caster that throws its shadow over him, unseen itself, and a stand-in for the room's mug</summary>
        void YetiProps(Vector3 toSun)
        {
            _mugMat = new Material(Resources.Load<Material>("RiderLit")) { name = "mug", color = new Color(0.55f, 0.32f, 0.12f) };
            _shade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _shade.transform.localScale = new Vector3(12, 12, 1);
            _shade.transform.SetPositionAndRotation(At(2) + toSun * 14, Quaternion.LookRotation(toSun));
            _shade.GetComponent<Renderer>().sharedMaterial = _mugMat; // the built-in one has no shadow pass here
            _shade.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            _mug = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _mug.GetComponent<Renderer>().sharedMaterial = _mugMat;
            _mug.transform.SetParent(_yeti.MugHand, false);
            _mug.transform.localScale = new Vector3(0.17f, 0.12f, 0.17f); // a cylinder is 1 m across and 2 m high
        }

        Vector3 At(float up) => WorldFrame.ToUnity(_state.x, _state.y, _state.z + up);

        /// <summary>the way from him to the camera: in front, a little to the side</summary>
        double Side => _state.heading - 0.45;

        /// <summary>the eye camera on that side of him (a heading, rad), looking at him</summary>
        void Look(App app, Shot s, double side)
        {
            double x = _state.x + s.Away * Math.Sin(side), y = _state.y + s.Away * Math.Cos(side);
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
            Look(app, Shots.First(s => s.Name == "chase"), Side);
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
            Line($"{SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}, {QualitySettings.antiAliasing}x MSAA asked");
            Line($"GPU at {Chase} m: {on.median:F2} ms with him ({with.Count} frames), {off.median:F2} ms without ({without.Count})");
            Line($"the yeti: {on.median - off.median:F2} ms (budget 1.00)");
            Line($"the slowest of the first 5 frames he is drawn on: {first:F1} ms");
        }
    }
}
