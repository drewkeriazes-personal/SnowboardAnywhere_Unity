using System;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// The DualSense extras the Input System cannot read, from the native HID reports: tilt to look (the drift learnt
    /// while the pad is still) and a quick sideways swipe on the touchpad, which changes camera. Port of the DualSense
    /// block of game/src/sim/Controls.ts readPad. <see cref="Frame"/> runs once a camera frame.
    /// </summary>
    public sealed class PadExtras
    {
        /// <summary>the look turn in px of mouse movement per radian (the cameras turn about 0.003 rad per px)</summary>
        const double GyroPxPerRad = 1 / 0.003;
        /// <summary>deg/s below which a rate is noise, and below which the drift is learnt</summary>
        const double GyroDead = 1.5, DriftBelow = 4;
        /// <summary>a turn over this many px holds free look for <see cref="LookHoldS"/></summary>
        const double LookHoldPx = 0.2, LookHoldS = 0.4;
        /// <summary>a swipe this far across the touchpad (of 1920) inside this many seconds changes camera</summary>
        const double Swipe = 550, SwipeS = 0.6;

        readonly double[] _bias = new double[3], _rate = new double[3];
        double _lookT;
        bool _swiping;
        double _swipeX0, _swipeT;

        /// <summary>Settings > Controller: gyro look on, its speed, and Invert look Y (which flips the gyro's pitch too)</summary>
        public bool Gyro { get; set; }
        public double GyroSpeed { get; set; } = 1;
        public bool InvertY { get; set; }

        /// <summary>this frame's look turn in px of mouse movement (0 unless gyro look is on)</summary>
        public double Dx { get; private set; }
        public double Dy { get; private set; }
        /// <summary>the pad was tilted just now: free look is held</summary>
        public bool Looking => _lookT > 0;
        /// <summary>a swipe changed camera this frame</summary>
        public bool Cycle { get; private set; }

        /// <summary>One frame: <paramref name="input"/> the latest report, or null with no DualSense reporting.</summary>
        public void Frame(double dt, DsInput input)
        {
            Dx = Dy = 0;
            Cycle = false;
            _lookT = Math.Max(0, _lookT - dt); // every frame, so a pad unplugged mid-turn lets go of free look
            if (input == null) { _swiping = false; return; }
            if (Gyro) Tilt(dt, input.gyro);
            // the swipe runs with gyro look off too
            if (!input.touchActive) _swiping = false;
            else if (!_swiping) { _swiping = true; _swipeX0 = input.touchX; _swipeT = 0; }
            else
            {
                _swipeT += dt;
                if (Math.Abs(input.touchX - _swipeX0) > Swipe && _swipeT < SwipeS) { Cycle = true; _swipeT = SwipeS; }
            }
        }

        void Tilt(double dt, double[] gyro)
        {
            for (int i = 0; i < 3; i++)
            {
                double r = gyro[i] - _bias[i];
                if (double.IsNaN(r)) { _rate[i] = 0; continue; }
                if (Math.Abs(r) < DriftBelow) _bias[i] += r * Math.Min(1, dt * 0.5);
                _rate[i] = Math.Abs(r) > GyroDead ? r - Math.Sign(r) * GyroDead : 0;
            }
            // y is yaw, x is pitch; TS's signs, which TS marks as a first guess to confirm on a DualSense
            double k = GyroPxPerRad * GyroSpeed * dt * Math.PI / 180;
            Dx = -_rate[1] * k;
            Dy = -_rate[0] * k * (InvertY ? -1 : 1);
            if (Math.Sqrt(Dx * Dx + Dy * Dy) > LookHoldPx) _lookT = LookHoldS;
        }
    }
}
