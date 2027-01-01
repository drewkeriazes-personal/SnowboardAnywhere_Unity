using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.ParkCheck
{
    /// <summary>
    /// One ride over a jump: the speed at the lip (over the map, m/s; NaN: never got there), where along the jump's line it came
    /// down (m; NaN: it did not) and how
    /// </summary>
    public readonly struct JumpRun
    {
        public readonly double Lip, Down;
        public readonly LandingQuality? Quality;

        public JumpRun(double lip, double down, LandingQuality? quality) { Lip = lip; Down = down; Quality = quality; }

        /// <summary>clean, on the landing's straight</summary>
        public bool LandsClean(JumpShape j) => Down >= j.LandingS && Down <= j.RunOutS && Quality == LandingQuality.Clean;
    }

    /// <summary>
    /// Parks laid on a pack's own ground as the game lays them at boot, and a rider over their jumps: the park check's ride and
    /// ParkSignSpeedTests'.
    /// </summary>
    public sealed class ParkRide
    {
        /// <summary>how long before the lip a pop starts to charge, and when it is let go (s)</summary>
        const double ChargeFrom = 0.75, PopAt = 0.03;

        readonly RideSession _session;
        public DemGround Ground => _session.Ground;
        public PackParks Parks { get; }
        /// <summary>how he pumps on the way: Realistic's own; `Timed`: and every pump squatted for at the best moment</summary>
        public PumpTune Pump = PumpTune.Real;
        public bool Timed;
        /// <summary>he pops off the lip as hard as he can: a full charge, a loaded nose and a squat</summary>
        public bool Pops;

        /// <param name="features">whose parks to lay: the pack's own, or another block for its ground</param>
        public ParkRide(LoadedPack pack, Features features)
        {
            _session = pack.Boot();
            PackParks.LoadGround(pack.Pack.Fine, features.Parks, pack.Pack.Moguls);
            Parks = PackParks.Lay(features, Ground);
        }

        /// <summary>
        /// Builds <see cref="Parks"/> into the snow and brings in the ground under `jumps`, whose rides stay on it. Lay anything
        /// else first: a jump is laid on natural snow with only the tiles a boot has.
        /// </summary>
        public void Build(IEnumerable<JumpShape> jumps)
        {
            foreach (var j in jumps) _session.LoadUnder(j.X, j.Y);
            Ground.edits = Parks.Ridden();
        }

        /// <summary>the ride from the run-in's start that has `speed` at the lip</summary>
        public JumpRun AtTheLip(JumpShape j, double speed)
        {
            if (!(speed > 0)) return new JumpRun(double.NaN, double.NaN, null);
            double from = 1.2 * speed;
            var run = Ride(j, 0, from);
            for (int i = 0; i < 20 && run.Lip > 0 && Math.Abs(run.Lip - speed) > 0.0005 * speed; i++)
                run = Ride(j, 0, from *= speed / run.Lip);
            return run;
        }

        /// <summary>a rider `from` m along the line, at `speed` over the map down it, on groomed snow</summary>
        public Rider Start(JumpShape j, double from, double speed)
        {
            var r = new Rider(Ground, null) { PressMode = PressMode.Off, PumpTune = Pump };
            r.Surface.Groomed = 1;
            j.PointAt(from, out double x, out double y);
            r.Reset(x, y, j.Heading);
            var n = Ground.groundNormal(x, y);
            r.Vx = Math.Sin(j.Heading) * speed; r.Vy = Math.Cos(j.Heading) * speed;
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            return r;
        }

        /// <summary>
        /// Down the line from `from` at `speed`, no input but a timed pump's squat and a pop, groomed, to the first landing past the
        /// lip. On the snow he is kept on the line, as a rider's edge keeps him where the hill falls away to a side.
        /// </summary>
        public JumpRun Ride(JumpShape j, double from, double speed)
        {
            double ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            var r = Start(j, from, speed);
            LandingQuality? quality = null;
            double lip = double.NaN;
            r.Landed += l => quality = l.Quality;
            var input = new Input();
            double at = from;
            if (Pops) r.JumpCharge = 1; // held since before a short run-in starts
            var pilot = Timed ? new PumpPilot() : null;
            for (double t = 0; t < 90; t += Tuning.Step)
            {
                bool was = r.OnGround;
                input.Squat = at < 0 && pilot != null && pilot.Squat(r, Tuning.Step); // soft knees at a lip take air out
                double toLip = (j.LipS - at) / Math.Max(1, r.Speed);
                bool near = Pops && r.OnGround && at < j.LipS && toLip < ChargeFrom;
                input.JumpReleased = near && toLip <= PopAt;
                input.JumpHeld = near && !input.JumpReleased;
                input.Lean = near ? 1 : 0;
                input.Squat |= near;
                r.Update(Tuning.Step, input);
                j.Local(r.X, r.Y, out double s, out double across);
                at = s;
                if (s > j.LipS && !was && r.OnGround) return new JumpRun(lip, s, quality);
                if (s > j.EndS + 2 && (r.OnGround || !Pops)) break; // a pop is followed down, however far past the jump
                if (!r.OnGround || s >= j.LipS) continue;
                double along = r.Vx * ux + r.Vy * uy;
                r.X -= uy * across; r.Y += ux * across; r.Z = Ground.groundHeight(r.X, r.Y);
                r.Vx = along * ux; r.Vy = along * uy; r.Heading = j.Heading;
                lip = along;
            }
            return new JumpRun(lip, double.NaN, quality);
        }
    }
}
