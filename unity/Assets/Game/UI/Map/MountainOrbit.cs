using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>A camera pose: pack metres, yaw from north toward east and pitch (negative looks down), radians.</summary>
    public struct CameraPose
    {
        public double X, Y, Z, Yaw, Pitch;
    }

    /// <summary>What the mountain view's camera needs from the game.</summary>
    public interface IMountainHost
    {
        /// <summary>pack height at x, y as loaded; NaN or infinite where nothing is</summary>
        double Ground(double x, double y);

        /// <summary>the ground round the camera is still streaming or building</summary>
        bool Busy { get; }

        /// <summary>where the rider lands at a zone, [x, y, heading], once the ground and the trees there are in</summary>
        double[] Spot(DropZone zone);

        /// <summary>where the camera is now</summary>
        CameraPose Camera { get; }

        void Place(CameraPose pose);
    }

    public enum FlightPhase
    {
        /// <summary>gliding down to hover over the zone</summary>
        Fly,
        /// <summary>waiting for the ground round the zone</summary>
        Wait,
        /// <summary>gliding down to the chase camera's pose behind the spot</summary>
        Land,
        /// <summary>waiting for the ground round the spot</summary>
        Settle,
    }

    public sealed class MountainFlight
    {
        public DropZone Zone { get; internal set; }
        public FlightPhase Phase { get; internal set; }
        /// <summary>seconds into the phase, and a glide's length</summary>
        public double T { get; internal set; }
        public double Duration { get; internal set; }
        public CameraPose From { get; internal set; }
        public CameraPose To { get; internal set; }
        /// <summary>frames in a row with nothing streaming or building</summary>
        public int Quiet { get; internal set; }
        /// <summary>the landing spot [x, y, heading]: the zone itself until the first wait ends</summary>
        public double[] Spot { get; internal set; }
    }

    /// <summary>What one flight frame did.</summary>
    public enum FlightStep { Moved, Waiting, Landed }

    /// <summary>
    /// The mountain view's camera: an orbit round a point over the resort (home over the lifts, from the base side looking
    /// up), steered by keys, sticks and drags and kept inside the pack, and the flight down to a picked drop zone: fly to
    /// 220 m over it, wait for the ground (three quiet frames, at most 8 s), find the spot, land in the chase camera's
    /// pose behind it, wait again, then the drop. Port of game/src/ui/MountainView.ts (the orbit and flight).
    /// </summary>
    public sealed class MountainOrbit
    {
        /// <summary>the camera's vertical field of view, degrees</summary>
        public const float Fov = 50;
        public const double PitchMin = -1.45, PitchMax = -0.2, DistMin = 250, HomePitch = -0.7;
        const double PortraitShare = 0.8, PortraitPitch = -0.32;
        const double CamClear = 40, HoverDist = 220, HoverPitch = -0.95;
        const double ChaseBack = 5.5, ChaseUp = 4.2, ChaseLook = 1.2;
        const double LandS = 1.2, WaitMaxS = 8;
        const int QuietFrames = 3;

        /// <summary>the point looked at (pack m), the distance (m), yaw and pitch (rad)</summary>
        public double TargetX { get; set; }
        public double TargetY { get; set; }
        public double Distance { get; set; }
        public double Yaw { get; set; }
        public double Pitch { get; set; } = HomePitch;
        /// <summary>the zone stepped to with Tab or the shoulders, or -1</summary>
        public int Focus { get; set; } = -1;
        public MountainFlight Flight { get; private set; }
        public double MaxDistance { get; }
        /// <summary>the lifts the view shows and frames (no carpets)</summary>
        public IReadOnlyList<MapLift> Lifts { get; }
        public IReadOnlyList<DropZone> Zones { get; }

        readonly IMountainHost _host;
        readonly Box _bounds;
        readonly (double x, double y, double dist, double yaw) _home;

        /// <param name="startX">the pack start, the home's middle when there are no lifts</param>
        public MountainOrbit(IMountainHost host, Box bounds, double startX, double startY, IEnumerable<MapLift> lifts,
            IReadOnlyList<DropZone> zones)
        {
            _host = host; _bounds = bounds; Zones = zones;
            var shown = lifts.Where(l => l.kind != LiftKind.carpet).ToList();
            Lifts = shown;
            var pts = shown.Count > 0
                ? shown.SelectMany(l => l.line).ToList()
                : new List<double[]> { new[] { startX, startY, 0 } };
            double x0 = pts.Min(q => q[0]), x1 = pts.Max(q => q[0]), y0 = pts.Min(q => q[1]), y1 = pts.Max(q => q[1]);
            double ux = shown.Sum(l => l.top[0] - l.bottom[0]), uy = shown.Sum(l => l.top[1] - l.bottom[1]);
            // all the lifts in view: their half span (at least 800 m) fills 80% of the half field of view
            double r = Math.Max(800, Geom2D.Length(x1 - x0, y1 - y0) / 2);
            _home = ((x0 + x1) / 2, (y0 + y1) / 2, r / Math.Tan(Fov * Math.PI / 360) * 0.8, shown.Count > 0 ? Math.Atan2(ux, uy) : 0);
            MaxDistance = _home.dist * 2.5;
            Reset();
        }

        /// <summary>the overview over the whole resort (Home)</summary>
        public void Reset()
        {
            TargetX = _home.x; TargetY = _home.y; Distance = _home.dist; Yaw = _home.yaw; Pitch = HomePitch; Focus = -1;
        }

        /// <summary>the ground height, 0 where nothing is loaded</summary>
        public double Ground(double x, double y)
        {
            double g = _host.Ground(x, y);
            return double.IsNaN(g) || double.IsInfinity(g) ? 0 : g;
        }

        public CameraPose Pose() => PoseAt(TargetX, TargetY, Ground(TargetX, TargetY), Distance, Yaw, Pitch);

        /// <summary>the overview for a picture on a wall, wherever the view is: nearer and lower, for some sky</summary>
        public CameraPose Portrait() =>
            PoseAt(_home.x, _home.y, Ground(_home.x, _home.y), _home.dist * PortraitShare, _home.yaw, PortraitPitch);

        /// <summary>the camera orbiting (tx, ty, tz) at <paramref name="dist"/>, kept 40 m over the ground under it</summary>
        public CameraPose PoseAt(double tx, double ty, double tz, double dist, double yaw, double pitch)
        {
            double c = Math.Cos(pitch), x = tx - Math.Sin(yaw) * c * dist, y = ty - Math.Cos(yaw) * c * dist;
            double z = Math.Max(tz - Math.Sin(pitch) * dist, Ground(x, y) + CamClear);
            return new CameraPose { X = x, Y = y, Z = z, Yaw = yaw, Pitch = pitch };
        }

        public void ZoomBy(double factor) => Distance = Math.Max(DistMin, Math.Min(MaxDistance, Distance * factor));

        /// <summary>
        /// One frame of held input, each axis -1 to 1: turn, tilt, zoom in, and pan right and forward (at 0.8 of the
        /// distance a second).
        /// </summary>
        public void Steer(double turn, double tilt, double zoom, double panX, double panY, double dt)
        {
            Yaw += turn * dt * 1.2;
            Pitch = Math.Max(PitchMin, Math.Min(PitchMax, Pitch + tilt * dt * 0.8));
            ZoomBy(Math.Exp(-zoom * dt * 1.5));
            if (panX != 0 || panY != 0) Pan(panX * dt * 0.8 * Distance, panY * dt * 0.8 * Distance);
        }

        /// <summary>
        /// A drag of (dx, dy) panel px on a panel <paramref name="height"/> px tall: a pan slides the map under the cursor,
        /// else it turns round the point and tilts.
        /// </summary>
        public void Drag(float dx, float dy, float height, bool pan)
        {
            if (pan) Pan(-dx / height * Distance, dy / height * Distance);
            else { Yaw -= dx * 0.005; Pitch = Math.Max(PitchMin, Math.Min(PitchMax, Pitch + dy * 0.004)); }
        }

        /// <summary>move the point looked at by (right, forward) metres of the view, kept inside the pack</summary>
        public void Pan(double right, double forward)
        {
            double s = Math.Sin(Yaw), c = Math.Cos(Yaw);
            TargetX = Math.Max(_bounds.MinX, Math.Min(_bounds.MaxX, TargetX + c * right + s * forward));
            TargetY = Math.Max(_bounds.MinY, Math.Min(_bounds.MaxY, TargetY - s * right + c * forward));
            Focus = -1;
        }

        /// <summary>the next (or previous) zone, the orbit turned to look at it from at most 2.5 km</summary>
        public void Cycle(int step)
        {
            int n = Zones.Count;
            if (n == 0) return;
            Focus = ((Focus < 0 ? (step > 0 ? -1 : 0) : Focus) + step + n) % n;
            var z = Zones[Focus];
            TargetX = z.x; TargetY = z.y; Distance = Math.Min(Distance, 2500);
        }

        /// <summary>fly down to a zone, from wherever the camera is; a flight under way is replaced</summary>
        public void Pick(DropZone zone)
        {
            var from = _host.Camera;
            var to = PoseAt(zone.x, zone.y, Math.Max(Ground(zone.x, zone.y), zone.z), HoverDist, Yaw, HoverPitch);
            double dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z, far = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            Flight = new MountainFlight
            {
                Zone = zone, Phase = FlightPhase.Fly, Duration = Math.Max(1.6, Math.Min(3.5, 1.4 + far / 5000)),
                From = from, To = to, Spot = new[] { zone.x, zone.y, 0 },
            };
        }

        public void CancelFlight() => Flight = null;

        /// <summary>
        /// One frame of the flight. On <see cref="FlightStep.Landed"/> the flight stays set, its spot final, for the
        /// caller to drop the rider there and end it.
        /// </summary>
        public FlightStep Fly(double dt)
        {
            var f = Flight;
            f.T += dt;
            if (f.Phase == FlightPhase.Fly || f.Phase == FlightPhase.Land)
            {
                Glide(f);
                return FlightStep.Moved;
            }
            f.Quiet = _host.Busy ? 0 : f.Quiet + 1;
            if (f.Quiet < QuietFrames && f.T < WaitMaxS) return FlightStep.Waiting;
            if (f.Phase == FlightPhase.Settle) return FlightStep.Landed;
            // the ground is in: the spot on the snow, then down to the chase camera's pose behind it
            var s = f.Spot = _host.Spot(f.Zone);
            double gz = Ground(s[0], s[1]);
            f.From = _host.Camera;
            f.To = new CameraPose
            {
                X = s[0] - Math.Sin(s[2]) * ChaseBack, Y = s[1] - Math.Cos(s[2]) * ChaseBack, Z = gz + ChaseUp,
                Yaw = s[2], Pitch = Math.Atan2(ChaseLook - ChaseUp, ChaseBack),
            };
            f.Phase = FlightPhase.Land; f.T = 0; f.Duration = LandS;
            return FlightStep.Waiting;
        }

        /// <summary>smoothstep from From to To (the yaw the short way round), arcing up 12% of the ground distance when flying</summary>
        void Glide(MountainFlight f)
        {
            double k = Math.Min(1, f.T / f.Duration), e = k * k * (3 - 2 * k);
            CameraPose a = f.From, b = f.To;
            double arc = f.Phase == FlightPhase.Fly ? Math.Sin(Math.PI * k) * 0.12 * Geom2D.Length(b.X - a.X, b.Y - a.Y) : 0;
            double dyaw = Math.Atan2(Math.Sin(b.Yaw - a.Yaw), Math.Cos(b.Yaw - a.Yaw));
            _host.Place(new CameraPose
            {
                X = a.X + (b.X - a.X) * e, Y = a.Y + (b.Y - a.Y) * e, Z = a.Z + (b.Z - a.Z) * e + arc,
                Yaw = a.Yaw + dyaw * e, Pitch = a.Pitch + (b.Pitch - a.Pitch) * e,
            });
            if (k < 1) return;
            f.Phase = f.Phase == FlightPhase.Fly ? FlightPhase.Wait : FlightPhase.Settle;
            f.T = 0; f.Quiet = 0;
        }
    }
}
