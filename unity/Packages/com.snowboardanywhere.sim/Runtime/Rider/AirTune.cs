using System;
using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The feel numbers of the park's air, per jump mode, and the `-airTrick` knobs over them: what a spin or flip started
    /// after the takeoff is worth, how late a pop still counts, and how built snow treats speed. Arcade's keep the air it
    /// has always had. Unity-only (no TS twin).
    /// </summary>
    public sealed class AirTune
    {
        public static readonly AirTune Arcade = new AirTune(0, 360, 0, 0, 0, 0, 0, 0, 0);
        public static readonly AirTune Real = new AirTune(0.4, 25, 0.1, 1, 1, 1.5, 8, 8.5, 13);

        static readonly string[] Names = { "spin", "flip", "pop", "ramp", "lip", "soak", "drop", "pophard", "popdrop" };

        /// <summary>the share of the full spin rate the steer has with no wind-up; a wind-up adds from there to all of it</summary>
        public readonly double Spin;
        /// <summary>how far W / S pitch the rider with no nollie or ollie loaded (degrees); 360 or more flips freely</summary>
        public readonly double Flip;
        /// <summary>how long after leaving the snow a pop still counts as one from the lip (s)</summary>
        public readonly double Pop;
        /// <summary>how much of the speed into built snow's curve it takes: 1 all of it, so a ramp adds none; 0 keeps the speed
        /// over the map, which gains on a ramp</summary>
        public readonly double Ramp;
        /// <summary>the share of a kicker's <see cref="JumpSpec.LipBoost"/> a launch gets</summary>
        public readonly double Lip;
        /// <summary>how much of a kicker's climb (m/s) knees held soft over the lip, a full squat, take out</summary>
        public readonly double Soak;
        /// <summary>
        /// off a kicker, the landing that is a fall: as hard as a drop of this many metres onto the flat; half of it is a sketchy one, 0 is
        /// off. A rider's legs take 1.5 m, 4 m can paralyse (docs/research/takeoff-physics.md)
        /// </summary>
        public readonly double Drop;
        /// <summary>
        /// the same for a jump popped off the kicker, which lands him from higher and further on: the drop that is a sketchy landing, and
        /// the one that is a fall (0 is off). A full pop at the speed a line brings comes down at up to 8 m on the packs' park jumps, and at
        /// the top of the speeds a sign calls good at up to about 13, which is also where soft legs give way (<see cref="LandTune.Soak"/>)
        /// </summary>
        public readonly double PopHard, PopDrop;

        public AirTune(double spin, double flip, double pop, double ramp, double lip, double soak, double drop,
            double popHard, double popDrop)
        {
            Spin = Math.Min(1, spin); Flip = flip; Pop = pop; Ramp = Math.Min(1, ramp); Lip = lip; Soak = soak; Drop = drop;
            PopHard = popHard; PopDrop = popDrop;
        }

        /// <summary>
        /// what a drop of this many metres onto the flat makes of a landing off a kicker, `popped` or ridden off; null where that is off
        /// and his legs judge it (<see cref="LandTune"/>)
        /// </summary>
        public LandingQuality? OffKicker(double drop, bool popped)
        {
            double hard = popped ? PopHard : Drop / 2, fall = popped ? PopDrop : Drop;
            if (!(fall > 0)) return null;
            return drop >= fall ? LandingQuality.Crash : hard > 0 && drop >= hard ? LandingQuality.Sketchy : LandingQuality.Clean;
        }

        public static AirTune For(JumpMode mode) => mode == JumpMode.Arcade ? Arcade : Real;

        /// <summary>
        /// Reads `-airTrick`: knobs `spin`, `flip`, `pop`, `ramp`, `lip`, `soak`, `drop`, `pophard`, `popdrop` over the jump mode's
        /// numbers (<see cref="Knobs.Read"/>). Null or empty is <see cref="For"/>.
        /// </summary>
        public static AirTune Parse(string text, JumpMode mode)
        {
            var d = For(mode);
            if (string.IsNullOrWhiteSpace(text)) return d;
            var v = new[] { d.Spin, d.Flip, d.Pop, d.Ramp, d.Lip, d.Soak, d.Drop, d.PopHard, d.PopDrop };
            Knobs.Read("air trick", text, Names, v);
            return new AirTune(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8]);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "spin={0},flip={1},pop={2},ramp={3},lip={4},soak={5},drop={6},pophard={7},popdrop={8}",
            Spin, Flip, Pop, Ramp, Lip, Soak, Drop, PopHard, PopDrop);
    }

    /// <summary>A pop still waiting just after the takeoff: a release while it waits pops as from the lip.</summary>
    public sealed class LatePop
    {
        /// <summary>seconds left (0: none waits)</summary>
        public double Left;
        /// <summary>the climb the lip gave for the held jump (m/s), handed back when the pop comes after all</summary>
        public double Lift;
        /// <summary>the lip has spent the held jump, so the charge goes when the wait ends</summary>
        public bool Spent;
        /// <summary>the snow's normal at the takeoff</summary>
        public readonly double[] N = new double[3];

        /// <summary>wait `seconds` for a release, off snow or a jib whose normal is `n`</summary>
        public void Open(double seconds, double[] n, double lift = 0, bool spent = false)
        {
            Left = seconds; Lift = lift; Spent = spent;
            Array.Copy(n, N, 3);
        }
    }
}
