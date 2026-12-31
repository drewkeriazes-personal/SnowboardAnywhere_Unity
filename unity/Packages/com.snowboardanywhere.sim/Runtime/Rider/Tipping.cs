using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>what going over an end of the balance costs: the trick just ends, a sketchy landing or a stop, or a fall. None: he
    /// cannot go over that way, however far out he leans</summary>
    public enum TipEnd { Off, Sketchy, Fall, None }

    /// <summary>
    /// The one balance he has to hold now, or has just lost: a press's, a loaded jump's or a rail's, how near he is to going over and what
    /// each end costs. The meter, the pad, the drawn body and the sound all read this, so they never disagree. Nothing in the ride does.
    /// </summary>
    public readonly struct Tipping
    {
        /// <summary>how long a lost one is shown (s)</summary>
        public const double LostFor = 0.5;
        /// <summary>a balance at its usual pace</summary>
        public const double Usual = 1 / 3.0;
        /// <summary>where the green ends, on the calmest balance and on the hardest</summary>
        const double SafeCalm = 0.45, SafeHard = 0.2;
        /// <summary>
        /// Where the red starts. A balance runs away faster the further out and the harder it is, and one seen 0.25 s late takes about a
        /// third of a second to save, so the red comes sooner the harder it is, with some amber always before it
        /// </summary>
        const double RedCalm = 0.73, RedHard = 0.27, AmberLeast = 0.1;
        /// <summary>how much of it shows in the hand and the ear over an end that is no fall</summary>
        const double Mild = 0.6;
        /// <summary>spun on the snow: flat across and what the leading edge adds, as shares of the green, and dug all the way in</summary>
        const double FlatAcross = 0.5, Leading = 0.45, DugIn = 0.9;

        public readonly bool On;
        /// <summary>side to side, on a rail or box, + to the right of his travel; else end to end, + the front one</summary>
        public readonly bool Across;
        /// <summary>the balance (-1 .. 1), 1 its tipping point, and how hard it is to hold (0 calm .. 1 hardest)</summary>
        public readonly double At, Hard;
        /// <summary>what the - and the + end cost</summary>
        public readonly TipEnd Minus, Plus;
        /// <summary>how far out the amber starts, and the red on an end that is a fall</summary>
        public readonly double Safe, Red;
        /// <summary>it tipped all the way, over the end <see cref="At"/> is at</summary>
        public readonly bool Lost;
        /// <summary>how much of it he is made to feel, past the meter; 0 in Arcade</summary>
        readonly double _cue;

        public Tipping(bool across, double at, TipEnd minus, TipEnd plus, double hard = Usual, bool lost = false, double cue = 1)
        {
            On = !double.IsNaN(at); Lost = lost; Across = across; At = at; Minus = minus; Plus = plus; Hard = hard; _cue = cue;
            Safe = Green(hard);
            Red = Math.Max(Safe + AmberLeast, RedCalm + (RedHard - RedCalm) * hard);
        }

        static double Green(double hard) => SafeCalm + (SafeHard - SafeCalm) * hard;

        /// <summary>what the end he is going to costs</summary>
        public TipEnd End => At < 0 ? Minus : Plus;

        /// <summary>how near he is to going over: 0 in the green, 0.5 where the red starts, 1 as he goes</summary>
        public double Near
        {
            get
            {
                double a = End == TipEnd.None ? 0 : Math.Abs(At);
                if (!On || Lost || a <= Safe) return 0;
                return _cue * (a < Red ? 0.5 * (a - Safe) / (Red - Safe) : Math.Min(1, 0.5 + 0.5 * (a - Red) / (1 - Red)));
            }
        }

        /// <summary><see cref="Near"/> for the hand and the ear: less where all he can lose is the trick</summary>
        public double Alarm => Near * (End == TipEnd.Fall ? 1 : Mild);

        /// <summary>the one just lost first, so the fail is always seen, else the one he holds. Arcade's grind gives no cues, so it
        /// shows no rail</summary>
        public static Tipping Of(Rider r)
        {
            if (!(r.LostAgo < LostFor) || r.LostOnRail && !(r.GrindTune.Cue > 0)) return Held(r);
            return new Tipping(r.LostOnRail, r.LostEnd, r.LostTo, r.LostTo, lost: true);
        }

        /// <summary>
        /// the balance he holds now. A rail's is also that of a press held on it (<see cref="Grind.OneMeter"/>); where the press keeps its
        /// own, the one nearer its end
        /// </summary>
        public static Tipping Held(Rider r)
        {
            bool rail = r.Grinding && r.GrindTune.Cue > 0, press = r.Pressing && !Grind.OneMeter(r);
            double cue = r.JumpMode == JumpMode.Real ? 1 : 0;
            if (rail && !(press && Math.Abs(r.PressBalance) > Math.Abs(r.Rail.Balance)))
                return new Tipping(true, r.Rail.Balance, Side(r, -1), Side(r, 1), Hardness(r),
                    cue: cue * Math.Min(1, r.GrindTune.Cue));
            if (r.Triggers.Flat) return new Tipping(false, Leans(r, Green(Hardness(r))), TipEnd.None, TipEnd.Fall, Hardness(r));
            if (!press) return default;
            var light = TipEnd.Off;
            var loaded = Press.Catches(r);
            return new Tipping(false, r.PressBalance, r.PressDir < 0 ? loaded : light, r.PressDir > 0 ? loaded : light, Hardness(r),
                cue: cue);
        }

        /// <summary>
        /// the board spun on the snow: his lean, live. Flat across it is part of the way to the fall, on the edge that leads nearly out
        /// of the green (`safe`); the edge that just holds him is the middle, and dug in he is far the other way. How near he is to a
        /// catch (<see cref="SwingState.Soon"/>) takes it on to the fall
        /// </summary>
        static double Leans(Rider r, double safe)
        {
            double tipped = SnowSpin.Tipped(r), flat = FlatAcross * safe * Math.Abs(Math.Sin(r.Triggers.Turned)), soon = r.Triggers.Soon;
            double lean = flat - tipped * (tipped < 0 ? Leading * safe : flat + DugIn);
            return Math.Max(lean, soon + (1 - soon) * Math.Min(0, lean));
        }

        /// <summary>what tipping off to a side of the rail costs him as he rides it now</summary>
        internal static TipEnd Side(Rider r, double side)
        {
            double cost = Grind.Severity(r, side);
            return cost >= Grind.FallAt ? TipEnd.Fall : cost >= Grind.SketchyAt ? TipEnd.Sketchy : TipEnd.Off;
        }

        /// <summary>
        /// from the sim's own difficulty (<see cref="Rider.Difficulty"/>, 1 for the usual pace): 0 on a box so wide it runs at 0.8
        /// of it, 1 at the hardest there is. Settings > Press balance speeds it up or slows it past that
        /// </summary>
        static double Hardness(Rider r)
        {
            double d = r.Difficulty * Tuning.PbLevel(r.PressMode).Item1;
            return Math.Max(0, Math.Min(1, d < 1 ? Usual - (1 - d) / 0.2 * Usual : Usual + (1 - Usual) * (d - 1) / (BalanceTask.Most - 1)));
        }
    }
}
