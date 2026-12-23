using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-pipeStills &lt;dir&gt;` with -pipeTest: a scripted run down the pack's pipe, or the test one, through the production ride, once in the
    /// chase camera and once in first person, at a fixed 60 frames a second. Each saves its second and third hits (the flat,
    /// the wall, the lip, the air, the way back down) as `chase-012-air.png` and a row per frame of the whole run in
    /// `chase.csv`: where he is, how his body stands and what the camera does. Then it quits, with exit code 1 when he fell
    /// or never made the hits.
    /// </summary>
    sealed class PipeStills
    {
        const int Fps = 60, Every = 6, FirstHit = 2, LastHit = 3;
        /// <summary>the run's longest (s), and the drop-in's</summary>
        const double Longest = 45, DropIn = 25;
        const double Line = 75;

        readonly string _dir;
        bool _driving;
        readonly PipePilot _pilot = new PipePilot(Line);

        PipeStills(string dir) { _dir = Path.GetFullPath(dir); }

        public static PipeStills FromOptions(GameOptions o) => o.PipeStills is string dir ? new PipeStills(dir) : null;

        /// <summary>The scripted hands: tuck in from above, then <see cref="PipePilot"/>'s.</summary>
        public void Drive(Sim.Input input, Rider r)
        {
            input.Steer = input.Lean = input.Balance = 0;
            input.Brake = input.Across = input.JumpHeld = input.JumpReleased = input.Grab = input.Squat = input.Skate = false;
            input.Tuck = _driving && r.Pipe.Shape == null && r.Pipe.Air == null;
            input.TuckDepth = 1;
            if (_driving) input.Steer = _pilot.Steer(r);
        }

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = 1f / Fps;
            app.OnRide(Mode.free);
            // the snow is what these are for: no readouts, no notices
            foreach (var ui in UnityEngine.Object.FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
                if (ui.rootVisualElement != null) ui.rootVisualElement.style.display = UnityEngine.UIElements.DisplayStyle.None;
            bool ok = true;
            foreach (var mode in new[] { CameraMode.chase, CameraMode.fp })
            {
                _driving = false;
                app.Rides.Place();
                yield return PerfRun.Settle(app.Scene, new PerfRow());
                app.Rides.Place();
                app.Scene.RideCamera.SetMode(mode);
                _driving = true;
                yield return Ride(app, mode, hits => ok &= hits > LastHit);
            }
            Application.Quit(ok ? 0 : 1);
        }

        IEnumerator Ride(App app, CameraMode mode, Action<int> done)
        {
            var r = app.Scene.Session.Rider;
            var cam = app.Scene.Rig.camera;
            var csv = new StringBuilder("t,phase,hit,down,across,height,speed,bodyAcross,bodyUp,camX,camY,camZ,fwdX,fwdY,fwdZ,upY,fov,viewX,viewY,viewZ\n");
            int hits = 0, still = 0;
            double t = 0;
            bool air = false, fell = false;
            while (t < Longest && !(t > DropIn && hits == 0))
            {
                yield return new WaitForEndOfFrame(); // the frame as drawn: the ride and the camera have both run
                t += Time.deltaTime;
                var p = r.Pipe.Shape ?? r.Pipe.Air;
                fell |= r.Crashed > 0;
                if (p == null) { if (hits > 0) break; continue; } // out past the end, or not in yet
                if (r.Pipe.Air != null && !air) hits++;
                air = r.Pipe.Air != null;
                p.Section(r.X, r.Y, r.Z, out double down, out double across, out double height);
                double wall = Math.Abs(p.Under(across, out _).Wall) / Tuning.D2R;
                string phase = air ? "air" : wall < 1 ? "flat" : wall < 70 ? "wall" : "lip";
                Row(csv, app, cam, r, t, phase, hits, down, across, height);
                bool shown = hits >= FirstHit - 1 && hits <= LastHit && !(hits == FirstHit - 1 && air);
                if (shown && still++ % Every == 0)
                    ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"{mode}-{still / Every:D3}-{phase}.png"));
            }
            File.WriteAllText(Path.Combine(_dir, $"{mode}.csv"), csv.ToString());
            Debug.Log($"PipeStills: {mode}: {hits} hits in {t:F1} s{(fell ? ", and he fell" : "")}, wrote {_dir}");
            done(fell ? 0 : hits);
        }

        static void Row(StringBuilder csv, App app, Camera cam, Rider r, double t, string phase, int hits, double down, double across, double height)
        {
            var at = cam.transform;
            var body = app.Scene.RiderBody;
            var view = cam.WorldToViewportPoint(WorldFrame.ToUnity(r.X, r.Y, r.Z + 0.8));
            var p = r.Pipe.Shape ?? r.Pipe.Air;
            p.FromPlan(0, 1, out double rx, out double ry);
            double lean = Vector3.Dot(body.up, WorldFrame.ToUnity(p.X + rx, p.Y + ry, 0) - WorldFrame.ToUnity(p.X, p.Y, 0));
            csv.Append(string.Format(CultureInfo.InvariantCulture, "{0:F3},{1},{2}", t, phase, hits));
            foreach (double v in new[]
            {
                down, across, height, r.Speed, lean, body.up.y, at.position.x, at.position.y, at.position.z,
                at.forward.x, at.forward.y, at.forward.z, at.up.y, cam.fieldOfView, view.x, view.y, view.z,
            }) csv.Append(string.Format(CultureInfo.InvariantCulture, ",{0:F3}", v));
            csv.Append('\n');
        }
    }
}
