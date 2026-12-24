using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>a moment made up for the speed's gauge or the balance meter (<see cref="RideHud.Pose"/>), in place of the
    /// rider's own</summary>
    sealed class GaugePose
    {
        public string Name;
        public double Speed;
        public RideReading Now;
        public JumpAhead Ahead;
        public Tipping Balance;
    }

    /// <summary>
    /// `-gaugeStills &lt;dir&gt;`: the real HUD over the resort's spawn, with each of the gauge's moments and the balance
    /// meter's given to it in turn, saved as `gauge-carve.png` and so on, then a long song's name and a trick's message in three
    /// windows, with no need to ride into one. Then it quits.
    /// </summary>
    sealed class GaugeStills
    {
        const double Mph = 2.23694;
        /// <summary>the gauge's fade and the longest hold are over (s)</summary>
        const float Settled = 2;
        const string LongSong = "The Long Way Down From the Top of the Back Bowls by The Last Chair Orchestra · Morning Powder";
        const string Trick = "Switch Frontside 720 Melon";
        /// <summary>the windows a song's name and a trick's message are shot in, and the UI scale</summary>
        static readonly (int wide, int high, float scale)[] Windows = { (1920, 1080, 1), (1920, 1080, 1.5f), (1280, 720, 1) };

        readonly string _dir;

        GaugeStills(string dir) { _dir = Path.GetFullPath(dir); }

        public static GaugeStills FromOptions(GameOptions o) => o.GaugeStills is string dir ? new GaugeStills(dir) : null;

        public IEnumerator Run(App app) => PerfRun.Guarded(Steps(app));

        IEnumerator Steps(App app)
        {
            Directory.CreateDirectory(_dir);
            app.OnRide(Mode.free);
            yield return PerfRun.Settle(app.Scene, new PerfRow());
            foreach (var pose in Poses())
            {
                app.Rides.PoseGauge(pose);
                yield return Shoot(pose.Name);
            }
            var (wide, high, mode) = (Screen.width, Screen.height, Screen.fullScreenMode);
            app.Rides.PoseGauge(Pose("words", 28, new RideReading { Grip = -0.65, Turn = -8 * Tuning.D2R }));
            foreach (var w in Windows)
            {
                Screen.SetResolution(w.wide, w.high, FullScreenMode.Windowed);
                app.PoseUiScale(w.scale);
                yield return new WaitForSeconds(Settled);
                app.Scene.Music.Announce(LongSong);
                app.Hud.Toast(Trick);
                yield return Shoot($"words-{w.wide}x{w.high}-{w.scale * 100:F0}");
            }
            Screen.SetResolution(wide, high, mode); // Unity keeps the last one for the next start
            yield return null;
            Application.Quit(0);
        }

        IEnumerator Shoot(string name)
        {
            yield return new WaitForSeconds(Settled);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_dir, $"gauge-{name}.png");
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log($"GaugeStills: {path}");
            yield return null;
        }

        static GaugePose Pose(string name, double mph, RideReading now, JumpAhead ahead = null)
        {
            now.Riding = true;
            now.Speed = mph / Mph;
            now.Toe = 1;
            return new GaugePose { Name = name, Speed = now.Speed, Now = now, Ahead = ahead };
        }

        static IEnumerable<GaugePose> Poses()
        {
            double Deg(double d) => d * Tuning.D2R;
            var jump = new JumpAhead();
            jump.Judge(JumpShape.Build(JumpSize.Medium, 0, 0, 0, 15), 16);

            yield return Pose("flat", 24, default);
            yield return Pose("easy", 26, new RideReading { Grip = 0.35, Turn = Deg(4) });
            yield return Pose("straight-air", 31, new RideReading { InAir = true, Upright = true, Lined = true });
            yield return Pose("carve", 28, new RideReading { Grip = -0.65, Turn = Deg(-8) });
            yield return Pose("limit", 36, new RideReading { Grip = 0.92, Turn = Deg(12) });
            yield return Pose("washout", 36, new RideReading { Grip = 1, Washout = 0.7, Turn = Deg(20) });
            yield return Pose("catch", 19, new RideReading { CatchRisk = 3, CatchSide = -1, Turn = Deg(68) });
            yield return Pose("let-go", 19, new RideReading { Lost = 1 });
            yield return Pose("jump", 32, default, jump);
            var late = new RideReading { InAir = true, Spin = Deg(110), Off = Deg(-70), Turn = Deg(-70), Upright = true, ToSnow = 0.3 };
            yield return Pose("air", 31, late);
            yield return Pose("powder", 11, new RideReading { NoseSink = 0.5, SinkSpeed = 11 / Mph });
            // the meter: held, near, about to fall, the end that is no fall and lost, on a nose press and on a slide off its worse side
            static Tipping Nose(double at) => new Tipping(false, at, TipEnd.Off, TipEnd.Fall);
            static Tipping Slide(double at) => new Tipping(true, at, TipEnd.Fall, TipEnd.Off);
            foreach (var (name, balance) in new[]
            {
                ("press-green", Nose(0.1)), ("press-yellow", Nose(0.47)), ("press-red", Nose(0.8)), ("press-drop", Nose(-0.75)),
                ("press-lost", new Tipping(false, 1, TipEnd.Fall, TipEnd.Fall, lost: true)),
                ("rail-green", Slide(-0.1)), ("rail-yellow", Slide(-0.47)), ("rail-red", Slide(-0.8)), ("rail-off", Slide(0.75)),
                ("rail-lost", new Tipping(true, -1, TipEnd.Fall, TipEnd.Fall, lost: true)),
                ("rail-tipped-off", new Tipping(true, 1, TipEnd.Off, TipEnd.Off, lost: true)),
                ("noseslide", new Tipping(true, 0.7, TipEnd.Sketchy, TipEnd.Fall, 0.8)),
            })
            {
                var pose = Pose(name, 17, default);
                pose.Balance = balance;
                yield return pose;
            }
        }
    }
}
