using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// The chase camera's frame of a rider arriving at a point, for stills: forest changes are judged at the chase camera
    /// (docs/port-decisions.md, Drew's calls), and a still has no ride to put one behind. The rider rides a straight line
    /// along the heading at a steady speed on the ground and reaches the point on the last of <see cref="Frames"/> 60 Hz
    /// frames of the production <see cref="ChaseCamera"/> (Chase framing, no free look, no tuck), so the camera has
    /// settled into its lag, lead and look-ahead as it does mid-run. TS compare.mjs --chase held the rider still at speed
    /// instead, which lets the lead carry the camera past its distance.
    /// </summary>
    public static class ChaseStill
    {
        /// <summary>3 s of frames: the slowest of the camera's eases (the chase position's, about 5 per second) has settled</summary>
        public const int Frames = 180;
        /// <summary>s a frame</summary>
        public const float Dt = 1 / 60f;

        /// <summary>
        /// The eye pose of the chase camera behind the rider of a chase view (<see cref="EyePose.chase"/>): at x, y heading
        /// h (degrees clockwise from north) at the view's speed, at its vertical fov. The pose keeps the view's id and
        /// weather; its eye is the camera's height over the ground under it. Throws where the path has no ground, or the
        /// frame comes out not finite.
        /// </summary>
        public static EyePose Eye(IGround ground, EyePose rider)
        {
            double speed = rider.chase ?? throw new ArgumentException($"view {rider.id} is not a chase view");
            var pose = Frame(ground, rider.x, rider.y, rider.h, speed, (float)rider.fov);
            var (cx, cy, cz) = WorldFrame.ToPack(pose.Position);
            var (tx, ty, tz) = WorldFrame.ToPack(pose.Target);
            double run = Math.Sqrt((tx - cx) * (tx - cx) + (ty - cy) * (ty - cy)), under = ground.groundHeight(cx, cy);
            var eye = new EyePose
            {
                id = rider.id, weather = rider.weather, x = cx, y = cy, fov = pose.Fov, eye = cz - under,
                h = (Math.Atan2(tx - cx, ty - cy) * 180 / Math.PI + 360) % 360, pitch = Math.Atan2(tz - cz, run) * 180 / Math.PI,
            };
            if (double.IsNaN(eye.eye + eye.h + eye.pitch + eye.x + eye.y))
                throw new InvalidOperationException($"the chase camera behind ({rider.x}, {rider.y}) gave no pose: {eye}");
            return eye;
        }

        /// <summary>the camera's pose (Unity space) on the frame the rider reaches (x, y)</summary>
        public static CameraPose Frame(IGround ground, double x, double y, double headingDeg, double speed, float fov)
        {
            var subject = new Arriving(ground);
            var r = subject.Rider;
            double h = headingDeg * Math.PI / 180, lastZ = double.NaN;
            var cam = new ChaseCamera(subject, () => 0.5f);
            CameraPose pose = default;
            foreach (var (px, py, z, vx, vy) in RunIn(ground, x, y, headingDeg, speed))
            {
                bool first = double.IsNaN(lastZ);
                if (first)
                {
                    r.Reset(px, py, h);
                    lastZ = z;
                }
                // ridden by hand, so the camera reads a rider on the snow at speed whatever the sim would make of the slope
                r.X = px; r.Y = py; r.Z = z; r.Heading = h; r.OnGround = true;
                r.Vx = vx; r.Vy = vy; r.Vz = (z - lastZ) / Dt;
                lastZ = z;
                pose = first ? cam.Snap(fov) : cam.Update(Dt, default, fov);
            }
            return pose;
        }

        /// <summary>
        /// the rider's place on the snow and level velocity on each frame of the ride in to (x, y), the last one there; throws
        /// where there is no ground on the way
        /// </summary>
        public static IEnumerable<(double x, double y, double z, double vx, double vy)> RunIn(IGround ground, double x, double y,
            double headingDeg, double speed)
        {
            double h = headingDeg * Math.PI / 180, sx = Math.Sin(h), sy = Math.Cos(h);
            for (int i = 0; i <= Frames; i++)
            {
                double back = speed * (Frames - i) * Dt, px = x - sx * back, py = y - sy * back, z = ground.groundHeight(px, py);
                if (double.IsNaN(z) || double.IsInfinity(z))
                    throw new InvalidOperationException($"no ground at ({px:F1}, {py:F1}) on the way to ({x}, {y})");
                yield return (px, py, z, sx * speed, sy * speed);
            }
        }

        /// <summary>the rider the camera follows, on the still's ground: no lift, no head, no bumps, no free look</summary>
        sealed class Arriving : ICameraSubject
        {
            readonly IGround ground;

            public Arriving(IGround g)
            {
                ground = g;
                Rider = new Rider(g, null);
            }

            public Rider Rider { get; }
            public bool Tuck => false;
            public bool OnLift => false;
            public bool LiftAirborne => false;

            public bool Eye(out Float3 eye)
            {
                eye = default;
                return false;
            }

            public double GroundHeight(double x, double y) => ground.groundHeight(x, y);
            public double BumpAt(double x, double y) => 0;

            public bool Absorb(double x, double y, out double z, out double vz, out double weight)
            {
                z = vz = weight = 0;
                return false;
            }

            /// <summary>only free look turns, and a still has none</summary>
            public Float3 TurnAboutUp(float degrees, Float3 v) =>
                degrees == 0 ? v : throw new NotSupportedException("a chase still has no free look");
        }
    }
}
