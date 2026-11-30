using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-067 (U-51): where the boots come down, from TS world/riderView/FootPose.ts updateFoot without the drawing.
    /// `u` is the rider's footU (0 strapped in, 1 on foot). Walking (u = 1) runs the <see cref="Gait"/>; while unstrapping
    /// the feet stand beside the body and each boot leaves a print as it steps off the binding onto the snow beside the
    /// board (front foot by u 0.6, back foot by 0.72: the board set-down). Strapping back in leaves none. Each plant goes to
    /// <see cref="onPlant"/> with the boot sink (TS events footPlant, Session: bootprints.add(plant, rider.sink)).
    /// Not ported: the skate stroke's prints (TS SkateLegs.ts, a boot beside the board while skating), which read the
    /// drawn board's matrix (U-61).
    /// </summary>
    public sealed class FootSteps
    {
        public readonly Gait gait;
        public Action<Plant, double> onPlant;
        readonly GaitInput gin = new GaitInput();
        readonly double[] prevStep = new double[2];
        bool active, gaitLive;
        double sink;

        /// <param name="ground">the snow height (pack metres) at a pack point (TS pack.groundHeight)</param>
        public FootSteps(Func<double, double, double> ground)
        {
            gait = new Gait(ground);
            gait.onPlant = p => onPlant?.Invoke(p, sink);
        }

        static double Smooth(double a, double b, double x) { double t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        /// <summary>per frame on the render pose (TS RiderView.update in RideFrame.syncView); `seated` on a chair</summary>
        public void Update(Rider r, double dt, bool seated = false)
        {
            double u = seated ? 0 : r.footU;
            if (u <= 0) { active = gaitLive = false; return; }
            if (!active) { active = true; gaitLive = false; prevStep[0] = prevStep[1] = u >= 1 ? 1 : 0; }
            sink = r.sink;
            double fall =Math.Sqrt(r.normal[0] * r.normal[0] + r.normal[1] * r.normal[1]);
            // slipping or kicking up steep snow smears the print downhill
            double smear = fall > 0.02 ? 0.12 * Smooth(25, 40, r.slopeDeg) + 0.15 * Math.Min(1, r.slideSpeed / 2) : 0;
            gin.x = r.x; gin.y = r.y; gin.z = r.z; gin.heading = r.heading; gin.vx = r.vx; gin.vy = r.vy; gin.onGround = r.onGround;
            gin.sink = r.sink; gin.sliding = r.slipping;
            gin.smearX = fall > 0.02 ? r.normal[0] / fall * smear : 0; gin.smearY = fall > 0.02 ? r.normal[1] / fall * smear : 0;
            if (u >= 1)
            {
                if (!gaitLive) { gait.Reset(gin); gaitLive = true; }
                gait.Update(dt, gin);
            }
            else { gait.Reset(gin); gaitLive = false; }
            // a print where each boot comes down beside the board on the way off
            for (int i = 0; i < 2; i++)
            {
                double k = i == 0 ? Smooth(0.38, 0.6, u) : Smooth(0.5, 0.72, u);
                var f = gait.feet[i];
                if (r.strapState == StrapState.off && prevStep[i] < 1 && k >= 1)
                    onPlant?.Invoke(new Plant { side = i, x = f.x, y = f.y, yaw = f.yaw, smearX = gin.smearX, smearY = gin.smearY }, sink);
                prevStep[i] = k;
            }
        }
    }
}
