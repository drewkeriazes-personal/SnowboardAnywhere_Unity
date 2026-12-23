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
        public BalanceReading Balance;
    }

    /// <summary>
    /// `-gaugeStills &lt;dir&gt;`: the real HUD over the resort's spawn, with each of the gauge's moments and the balance
    /// meter's given to it in turn, saved as `gauge-carve.png` and so on, with no need to ride into one. Then it quits.
    /// </summary>
    sealed class GaugeStills
    {
        const double Mph = 2.23694;
        /// <summary>the gauge's fade and the longest hold are over (s)</summary>
        const float Settled = 2;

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
                yield return new WaitForSeconds(Settled);
                yield return new WaitForEndOfFrame();
                string path = Path.Combine(_dir, $"gauge-{pose.Name}.png");
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log($"GaugeStills: {path}");
                yield return null;
            }
            Application.Quit(0);
        }

        static IEnumerable<GaugePose> Poses()
        {
            GaugePose Pose(string name, double mph, RideReading now, JumpAhead ahead = null)
            {
                now.Riding = true;
                now.Speed = mph / Mph;
                now.Toe = 1;
                return new GaugePose { Name = name, Speed = now.Speed, Now = now, Ahead = ahead };
            }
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
            // the meter: held, near and lost on a nose press and on a rail, and a noseslide near its loaded side
            foreach (var (name, balance) in new[]
            {
                ("press-green", new BalanceReading(false, 0.25, 1)), ("press-yellow", new BalanceReading(false, 0.75, 1)),
                ("press-red", new BalanceReading(false, 1, 0, lost: true)),
                ("rail-green", new BalanceReading(true, -0.3, 0)), ("rail-yellow", new BalanceReading(true, -0.75, 0)),
                ("rail-red", new BalanceReading(true, -1, 0, lost: true)), ("noseslide", new BalanceReading(true, 0.7, 1, 0.8)),
            })
            {
                var pose = Pose(name, 17, default);
                pose.Balance = balance;
                yield return pose;
            }
        }
    }
}
