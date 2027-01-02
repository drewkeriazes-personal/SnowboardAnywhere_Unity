using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-meetStills &lt;dir&gt;`: a scripted ride down the run at the start (-x -y pick another) at a fixed 60 frames a second in the chase
    /// camera, until the fast locals have been by <see cref="Meetings"/> times. While one is near it saves a picture every sixth frame
    /// as `00123.png`, and a row for each of them and frame in `meet.csv`. Exit code 1 when nobody came, or the rider was hit.
    /// </summary>
    sealed class MateStills
    {
        public const uint Seed = 7;
        const int Fps = 60, Every = 6, Meetings = 3;
        /// <summary>the longest it rides (s), and a picture is taken with one of them this near (m)</summary>
        const double Longest = 240, NearM = 45;
        /// <summary>his speed (m/s), how far down the run he aims (m), and what a full push of the stick pulls (m/s^2)</summary>
        const double Pace = 13, LookM = 14, Pull = 9;

        readonly string _dir;
        bool _driving;

        MateStills(string dir) { _dir = Path.GetFullPath(dir); }

        public static MateStills FromOptions(GameOptions o) => o.MeetStills is string dir ? new MateStills(dir) : null;

        /// <summary>The scripted hands: along the nearest run at an easy pace.</summary>
        public void Drive(Sim.Input input, Rider r, CrowdLines lines)
        {
            input.Steer = input.Lean = input.Balance = input.Fore = 0;
            input.Brake = input.JumpHeld = input.JumpReleased = input.Grab = input.Squat = input.Skate = input.Tuck = false;
            if (!_driving) return;
            CrowdLine best = null;
            double least = double.PositiveInfinity, s = 0;
            foreach (var line in lines.Lines)
            {
                double at = line.Nearest(r.X, r.Y, out double off);
                if (off < least && at < line.Length - LookM) (best, least, s) = (line, off, at);
            }
            if (best == null) return;
            best.Bend(s + LookM, out double x, out double y, out _, out _);
            double way = r.Speed > 1.5 ? Math.Atan2(r.Vx, r.Vy) : r.Heading;
            double turn = RiderMath.Wrap(Math.Atan2(x - r.X, y - r.Y) - way);
            input.Steer = Math.Clamp(2 * Math.Max(9, r.Speed * r.Speed) * Math.Sin(Math.Clamp(turn, -1.5, 1.5)) / LookM / Pull, -1, 1);
            input.Brake = r.Speed > Pace + 1;
            input.BrakeDepth = Math.Clamp(0.35 + (r.Speed - Pace) / 7, 0, 1);
            input.Skate = r.Speed < 4;
        }

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            Time.captureDeltaTime = 1f / Fps;
            app.OnRide(Mode.free);
            app.Scene.RideCamera.SetMode(CameraMode.chase);
            app.Rides.Place();
            yield return PerfRun.Settle(app.Scene, new PerfRow());
            app.Rides.Place();
            var (mates, rider) = (app.Rides.Mates, app.Scene.Session.Rider);
            mates.Clear(); // whoever came while the mountain was loading
            int before = mates.Meetings;
            _driving = true;
            var csv = new StringBuilder("frame,who,phase,ahead,right,speed,player,slash\n");
            double t = 0;
            for (int frame = 0; t < Longest && (mates.Meetings - before < Meetings || mates.Out.Count > 0); frame++)
            {
                yield return new WaitForEndOfFrame(); // the frame as drawn: the ride and the camera have both run
                t += Time.deltaTime;
                bool near = false;
                foreach (var m in mates.Out)
                {
                    near |= Geom2D.Length(m.Body.X - rider.X, m.Body.Y - rider.Y) < NearM;
                    csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3:F1},{4:F1},{5:F1},{6:F1},{7}\n",
                        frame, m.Style.Who, m.Phase, m.Ahead, m.Right, m.Body.Speed, rider.Speed, m.Slashing ? 1 : 0);
                }
                if (near && frame % Every == 0) ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"{frame:D5}.png"));
            }
            File.WriteAllText(Path.Combine(_dir, "meet.csv"), csv.ToString());
            Debug.Log($"MateStills: {mates.Meetings - before} meetings in {t:F0} s, {mates.Bails} bails, "
                + $"{mates.Shoves} shoves, {mates.Falls} falls, wrote {_dir}");
            Application.Quit(mates.Meetings > before && mates.Shoves + mates.Falls == 0 ? 0 : 1);
        }
    }
}
