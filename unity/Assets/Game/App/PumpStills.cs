using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-pumpStills &lt;dir&gt;` with -pumpTest: a scripted run over the test rollers through the production ride at a fixed 60 frames a
    /// second, pumping by himself and then with the squat timed (<see cref="PumpPilot"/>), each in the chase camera and in first
    /// person. Each run saves the rollers as `chase-own-012.png` and a row per frame in `chase-own.csv`: where he is, his speed,
    /// his legs and his squat. Then it quits, with exit code 1 when he fell or never got over them.
    /// </summary>
    sealed class PumpStills
    {
        const int Fps = 60, Every = 6;
        /// <summary>a run's longest (s)</summary>
        const double Longest = 40;
        /// <summary>he tucks down to this far above the rollers, and is shown from there to this far past them (m)</summary>
        const double Before = 8, Past = 10;
        /// <summary>the heading back to the middle for each metre off it (rad), and the steer for each radian off that</summary>
        const double Middle = 0.05, Pull = 2.5;

        readonly string _dir;
        RollerShape _rollers;
        PumpPilot _pilot;
        bool _driving;

        PumpStills(string dir) { _dir = Path.GetFullPath(dir); }

        public static PumpStills FromOptions(GameOptions o) => o.PumpStills is string dir ? new PumpStills(dir) : null;

        /// <summary>The scripted hands: straight down the middle, tucked to the rollers, then up, squatting when a pump is timed.</summary>
        public void Drive(Sim.Input input, Rider r)
        {
            input.Steer = input.Lean = input.Balance = input.Fore = 0;
            input.Brake = input.JumpHeld = input.JumpReleased = input.Grab = input.Squat = input.Skate = input.Tuck = false;
            if (!_driving) return;
            double s = Along(r, out double off);
            input.Tuck = s < -Before;
            input.TuckDepth = 1;
            input.Steer = Math.Clamp(RiderMath.Wrap(_rollers.Heading - Math.Clamp(off * Middle, -0.3, 0.3) - r.Heading) * Pull, -1, 1);
            if (_pilot != null && !input.Tuck) input.Squat = _pilot.Squat(r, Time.deltaTime);
        }

        double Along(Rider r, out double off)
        {
            double sin = Math.Sin(_rollers.Heading), cos = Math.Cos(_rollers.Heading), dx = r.X - _rollers.X, dy = r.Y - _rollers.Y;
            off = dx * cos - dy * sin;
            return dx * sin + dy * cos;
        }

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = 1f / Fps;
            app.OnRide(Mode.free);
            foreach (var ui in UnityEngine.Object.FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
                if (ui.rootVisualElement != null) ui.rootVisualElement.style.display = UnityEngine.UIElements.DisplayStyle.None;
            _rollers = app.Scene.Rollers;
            bool ok = _rollers != null;
            if (!ok) Debug.LogError("PumpStills: no rollers; give it -pumpTest");
            foreach (var mode in new[] { CameraMode.chase, CameraMode.fp })
                foreach (bool timed in new[] { false, true })
                {
                    if (_rollers == null) break;
                    _driving = false;
                    app.Rides.Place();
                    yield return PerfRun.Settle(app.Scene, new PerfRow());
                    app.Rides.Place();
                    app.Scene.RideCamera.SetMode(mode);
                    _pilot = timed ? new PumpPilot() : null;
                    _driving = true;
                    yield return Ride(app, $"{mode}-{(timed ? "timed" : "own")}", over => ok &= over);
                }
            Application.Quit(ok ? 0 : 1);
        }

        IEnumerator Ride(App app, string name, Action<bool> done)
        {
            var r = app.Scene.Session.Rider;
            var csv = new StringBuilder("t,along,speed,legs,hips,squat\n");
            int frame = 0;
            double t = 0, s = double.NegativeInfinity, before = double.NaN;
            while (t < Longest && s < _rollers.Length + Past && !(r.Crashed > 0))
            {
                yield return new WaitForEndOfFrame(); // the frame as drawn: the ride and the camera have both run
                t += Time.deltaTime;
                s = Along(r, out _);
                if (s < -Before) continue;
                if (double.IsNaN(before)) before = r.Speed;
                csv.AppendFormat(CultureInfo.InvariantCulture, "{0:F3},{1:F2},{2:F3},{3:F3},{4:F3},{5:F2}\n",
                    t, s, r.Speed, r.Legs.At, r.Legs.Hips, r.Squat);
                if (frame++ % Every == 0) ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"{name}-{frame / Every:D3}.png"));
            }
            bool over = s >= _rollers.Length + Past && !(r.Crashed > 0);
            File.WriteAllText(Path.Combine(_dir, name + ".csv"), csv.ToString());
            Debug.Log($"PumpStills: {name}: {before:F2} m/s in, {r.Speed:F2} out"
                + $"{(over ? "" : ", and he never got over them")}, wrote {_dir}");
            done(over);
        }
    }
}
