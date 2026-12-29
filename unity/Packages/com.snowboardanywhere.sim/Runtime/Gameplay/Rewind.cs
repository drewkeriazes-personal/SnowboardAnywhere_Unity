using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The practice rewind: while its key is held the rider scrubs back along the <see cref="Replay"/> (the sim stands
    /// still); let go and the ride carries on from the last moment on the snow before there (not mid-air, not crashed).
    /// Port of game/src/states/RewindState.ts and Session.ts rewindTo.
    /// </summary>
    public sealed class Rewind
    {
        /// <summary>recording seconds gone back per second held</summary>
        public const double Rate = 2;

        /// <summary>how far back (s)</summary>
        public double Back { get; private set; }

        /// <summary>the key is held, and there is a recording on the board to go back along</summary>
        public static bool Wanted(bool held, bool outrunOn, bool onLift, Replay replay, Rider rider) =>
            held && !outrunOn && !onLift && replay.samples.Count > 1 && rider.StrapState == StrapState.None;

        /// <summary>one frame held: the recorded state that far back, to overlay on the rider (null with no recording)</summary>
        public ReplaySample Frame(Replay replay, double dt)
        {
            Back = Math.Min(Back + dt * Rate, replay.t - replay.start);
            return replay.at(replay.t - Back);
        }

        /// <summary>
        /// Let go: the sim's rider back, then on the snow at the last good sample with the recording cut there. False when
        /// there is none (airborne or crashed all the way back): the ride carries on where it was.
        /// </summary>
        public bool Land(Replay replay, Rider rider, IGround ground)
        {
            var g = replay.goodGround(replay.t - Back);
            replay.restore(rider);
            Back = 0;
            if (g == null) return false;
            PutBack(rider, g, ground);
            replay.truncate(g.t);
            return true;
        }

        /// <summary>the rider at a recorded moment on the snow, moving as it was, with the air and crash state cleared</summary>
        static void PutBack(Rider r, ReplaySample s, IGround ground)
        {
            r.X = s.x; r.Y = s.y; r.Z = ground.groundHeight(s.x, s.y, s.z);
            r.Vx = s.vx; r.Vy = s.vy; r.Vz = 0;
            r.Heading = s.hd; r.BoardYaw = s.h; r.Switch = (s.f & 8) != 0;
            r.OnGround = true; r.IsOnFoot = s.on != 0; r.Crashed = 0; r.DropGrind(); r.Legs = default; r.ForgetLost();
            r.Flip = 0; r.FlipRate = 0; r.Spin = 0; r.SpinCharge = 0; r.AirTime = 0; r.SpendJump(); r.OffKicker = r.PoppedKicker = false;
            r.EndSkate();
            r.LandingShock = 0; r.LandingSoak = 0; r.Washout = 0; r.CrashSide = 0; r.SettleTo = 0;
        }
    }
}
