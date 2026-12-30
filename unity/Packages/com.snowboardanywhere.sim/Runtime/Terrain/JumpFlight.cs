namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A rider's flight off a jump's lip, worked out whole before he leaves it (<see cref="JumpShape.Fly"/>): plain projectile
    /// motion, so where he comes down does not depend on how often it is asked. Distances are along the jump's line.
    /// </summary>
    public readonly struct JumpFlight
    {
        const double G = 9.81;

        /// <summary>the speed over the map and the speed up he leaves with (m/s)</summary>
        public readonly double Speed, Up;
        /// <summary>
        /// how long he is in the air (s), where he comes down (m along the line), and his speed over the map once he has
        /// </summary>
        public readonly double Time, DownS, After;

        internal JumpFlight(double speed, double up, double time, double downS, double after)
        {
            Speed = speed; Up = up; Time = time; DownS = downS; After = after;
        }

        /// <summary>how far past the lip he is `t` s after it (m), and how high over it</summary>
        public double Along(double t) => Speed * t;
        public double Rise(double t) => Up * t - G * t * t / 2;

        /// <summary>whether he comes down on the straight landing, `spare` m or more inside its ends</summary>
        public bool Lands(JumpShape jump, double spare) => Time > 0 && DownS >= jump.LandingS + spare && DownS <= jump.RunOutS - spare;
    }
}
