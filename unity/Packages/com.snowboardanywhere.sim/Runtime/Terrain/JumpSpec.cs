namespace SnowboardAnywhere.Sim
{
    public enum JumpSize { Small, Medium, Large }

    /// <summary>A park jump's build numbers: metres (lengths horizontal, along the line) and degrees.</summary>
    public sealed class JumpSpec
    {
        /// <summary>the takeoff: the run-in curve's radius, the straight face's length up to the lip, the lip's angle, its width</summary>
        public double Transition, Face, LipDeg, Width;
        /// <summary>the longest the face may grow on a gentle hill, which lifts the lip and the landing together</summary>
        public double MaxFace;
        /// <summary>
        /// how far the snow falls behind the lip to the deck, and how steep the takeoff's back is just behind it. A drop past the lip's
        /// height leaves an open gap down to the hill
        /// </summary>
        public double Drop, CutDeg;
        /// <summary>from the lip to the knuckle, and the least of it that is still this size</summary>
        public double Table, MinTable;
        /// <summary>
        /// how far the landing's crown stays under the lip where the hill allows it, and the steepest its back climbs from the
        /// deck: what a rider who comes up short hits
        /// </summary>
        public double Step, BackDeg;
        /// <summary>the landing: the knuckle's radius, its angle, the straight's length and the least of it, the run-out's radius</summary>
        public double Knuckle, LandingDeg, Landing, MinLanding, RunOut;
        /// <summary>the landing's width at the knuckle, wider than the takeoff (Commons: Wintersports terrain park P1391)</summary>
        public double LandingWidth;
        /// <summary>
        /// how many times the speed the snow carried a rider over the lip with he leaves it with: a kicker costs the speed it
        /// climbs, and this gives the air back evenly, whatever the line. Set so a straight run at any speed flies as far as
        /// it would keeping its speed over the map, the air the packs' park lines are spaced for
        /// </summary>
        public double LipBoost;
        /// <summary>
        /// how fast (m/s) the lip sends a rider up at the speed the size is meant for: a faster run-in gets a flatter lip that
        /// climbs the same (<see cref="JumpFit"/>), so the air stays the size's own
        /// </summary>
        public double Climb;

        /// <summary>the same jump with another table, landing angle and landing length</summary>
        internal JumpSpec With(double table, double landingDeg, double landing)
        {
            var spec = (JumpSpec)MemberwiseClone();
            spec.Table = table; spec.LandingDeg = landingDeg; spec.Landing = spec.MinLanding = landing;
            return spec;
        }

        /// <summary>
        /// Tables of 3 to 6, 8 to 12 and 14 to 20 m and lips of 20 to 35 deg (McNeil et al. 2012,
        /// docs/research/takeoff-physics.md); transitions of 6 to 14 m keep the pull at the lip near 2.5 g at the speed that
        /// lands each one. A Small is a tabletop with a step down behind its lip; a Medium and a Large are a takeoff and a
        /// landing with a drop between them.
        /// </summary>
        public static JumpSpec For(JumpSize size) => size switch
        {
            JumpSize.Small => new JumpSpec
            {
                Transition = 6, Face = 0.3, LipDeg = 22, Width = 4, MaxFace = 2.2, LipBoost = 1.04, Climb = 2.9,
                Drop = 0.5, CutDeg = 60, Table = 5.5, MinTable = 3, Step = 0.2, BackDeg = 10,
                Knuckle = 2, LandingDeg = 28, Landing = 6, MinLanding = 2.7, RunOut = 10, LandingWidth = 7,
            },
            JumpSize.Medium => new JumpSpec
            {
                Transition = 10, Face = 0.5, LipDeg = 27, Width = 6, MaxFace = 3, LipBoost = 1.1, Climb = 4.9,
                Drop = 2, CutDeg = 70, Table = 11, MinTable = 8, Step = 0.8, BackDeg = 20,
                Knuckle = 3, LandingDeg = 31, Landing = 10, MinLanding = 4, RunOut = 15, LandingWidth = 11,
            },
            _ => new JumpSpec
            {
                Transition = 14, Face = 0.8, LipDeg = 32, Width = 8, MaxFace = 4, LipBoost = 1.16, Climb = 7.5,
                Drop = 3.2, CutDeg = 70, Table = 18, MinTable = 14, Step = 1.2, BackDeg = 20,
                Knuckle = 4, LandingDeg = 34, Landing = 14, MinLanding = 5, RunOut = 20, LandingWidth = 15,
            },
        };
    }
}
