using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What the sim says of the rider this frame, as the gauge round the speed needs it (<see cref="RideGaugeState"/>): a value
    /// the sim leaves stale off the snow is only taken on it. Angles in rad, + to the right; sides +1 right, -1 left.
    /// </summary>
    public struct RideReading
    {
        /// <summary>he is on his board, in a fall too; and the side whose edge let go or caught, and put him down (0 none)</summary>
        public bool Riding;
        public double Lost;
        public double Speed;
        /// <summary>the board off his travel</summary>
        public double Turn;
        /// <summary>the side of the board his toes are on; 0 on skis</summary>
        public int Toe;

        /// <summary>
        /// the share of the edge's hold in use, signed by the edge (<see cref="Rider.GripUsed"/>) and all of it while the edge lets
        /// go; and how far that has got (0..1, then he is down)
        /// </summary>
        public double Grip, Washout;
        /// <summary>the edge catch's chance a second, how near a hung butter is to one (0..1), and the edge it would be</summary>
        public double CatchRisk, Hang, CatchSide;
        /// <summary>how far the nose is down in deep snow (0..1), and the speed (m/s) under which it sinks</summary>
        public double NoseSink, SinkSpeed;

        /// <summary>in the air and turning: how far, the board off a clean landing's middle, and how he would land now</summary>
        public bool InAir;
        public double Spin, Flip, Off, ToSnow;
        public bool Lined, Upright;
        /// <summary>how far off his travel is clean (rad); and he is coming down too hard for straight legs (<see cref="LandingAim.GetLow"/>)</summary>
        public double Clean;
        public bool GetLow;

        /// <summary>`ground`: the snow's height under him, for <see cref="ToSnow"/></summary>
        public static RideReading Of(Rider r, double ground)
        {
            var s = new RideReading
            {
                Riding = !r.Unstrapped, Speed = r.Speed, SinkSpeed = r.SinkSpeed,
                Toe = r.Discipline == Discipline.Board ? (int)r.ToeSign : 0,
            };
            if (r.Crashed > 0) { s.Lost = r.CrashSide; return s; } // down: nothing of the ride to read, the board straight
            s.Turn = RiderMath.Wrap(r.BoardYaw - r.TravelYaw);
            if (r.Grinding) return s; // its balance is over his head (BalanceMeter)
            if (r.OnGround)
            {
                s.Washout = r.Washout;
                s.Grip = r.Washout > 0 ? r.GripUsed < 0 ? -1 : 1 : r.GripUsed;
                s.CatchRisk = r.CatchRisk; s.Hang = r.Triggers.Warns; s.CatchSide = r.CatchSide;
                s.NoseSink = r.NoseSink;
            }
            else
            {
                s.InAir = !LandingAim.OntoJib(r) && r.Rail.TipOff < Grind.SketchyAt; // tipped off a rail, no angle is clean
                s.Spin = r.Spin; s.Flip = r.Flip;
                s.Off = LandingAim.Off(r); s.Lined = LandingAim.Lined(r); s.Upright = LandingAim.Upright(r);
                s.Clean = LandingAim.Clean(r);
                s.ToSnow = LandingAim.Time(r, ground);
                s.GetLow = s.InAir && LandingAim.GetLow(r);
                // the spin carries the travel's yaw round with the board
                s.Turn = s.Off + RiderMath.Wrap(r.BoardYaw - r.Heading);
            }
            return s;
        }
    }
}
