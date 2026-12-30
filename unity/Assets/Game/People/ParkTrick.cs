using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>what a park rider does over a jump, the hardest last</summary>
    public enum ParkTrickKind { Straight, Grab, Half, Full, OneAndHalf, Flip, Double }

    /// <summary>what a rider likes to do: keep it easy, grab, or spin</summary>
    public enum ParkTaste { Mellow, Grabber, Spinner }

    /// <summary>A rider's own way of riding, the same on every jump: his taste, the grab he goes to and the way he spins.</summary>
    public readonly struct ParkFlair
    {
        public readonly ParkTaste Taste;
        public readonly ParkAir Grab;
        public readonly bool Right;

        public ParkFlair(ParkTaste taste, ParkAir grab, bool right)
        {
            Taste = taste; Grab = grab; Right = right;
        }

        public static ParkFlair Draw(Rng rng) =>
            new ParkFlair((ParkTaste)(int)(3 * rng.next()), ParkAir.Indy + (int)(3 * rng.next()), rng.next() < 0.5);
    }

    /// <summary>
    /// One trick over a jump: how he holds himself, when, and how far round he turns and flips. It is picked before the lip, so his
    /// shoulders can wind up for it; the flight decides which, so every turn is finished before the snow comes. All of it is worked
    /// out from the time in the air alone: the frame rate changes nothing.
    /// </summary>
    public readonly struct ParkTrick
    {
        public readonly ParkTrickKind Kind;
        public readonly ParkAir Air;
        /// <summary>all the way he turns (deg, + to his right) and flips (deg, + forward)</summary>
        public readonly int Spin, Flip;
        /// <summary>he reaches for the board this long after the lip, and starts to let go this long before the snow (s)</summary>
        public readonly double Reaches, LetsGo;
        /// <summary>how far he pushes the board round and brings it back, for style (deg, + to his right)</summary>
        public readonly double Tweak;

        public ParkTrick(ParkTrickKind kind, ParkAir air, int spin = 0, int flip = 0, double reaches = ParkBody.OpenS,
            double letsGo = ParkBody.LetGoS, double tweak = 0)
        {
            Kind = kind; Air = air; Spin = spin; Flip = flip; Reaches = reaches; LetsGo = letsGo; Tweak = tweak;
        }

        /// <summary>
        /// each kind: how often it is done, how far round it goes (deg), and the skill, the flight (s) and the jump it asks for. Of
        /// the tricks, the harder the rarer; the shares are taste
        /// </summary>
        static readonly (ParkTrickKind kind, double often, int turn, double skill, double time, JumpSize size)[] Kinds =
        {
            (ParkTrickKind.Straight, 18, 0, 0, 0, JumpSize.Small),
            (ParkTrickKind.Grab, 30, 0, 0.35, ParkBody.GrabS, JumpSize.Small),
            (ParkTrickKind.Half, 15, 180, 0.5, 0.65, JumpSize.Small),
            (ParkTrickKind.Full, 12, 360, 0.55, 0.95, JumpSize.Medium),
            (ParkTrickKind.OneAndHalf, 10, 540, 0.75, 1.15, JumpSize.Large),
            (ParkTrickKind.Flip, 8, 360, 0.85, 1.3, JumpSize.Large),
            (ParkTrickKind.Double, 4.5, 720, 0.88, 1.4, JumpSize.Large),
        };

        /// <summary>as many times as often as that, by taste, in the order of the kinds</summary>
        static readonly double[][] Tastes =
        {
            new[] { 1.5, 1, 1, 0.6, 0.3, 0.3, 0.3 },
            new[] { 0.7, 1.7, 0.6, 0.7, 1, 1, 1 },
            new[] { 0.6, 0.6, 1.5, 1.7, 1.7, 1.3, 1.7 },
        };

        /// <summary>
        /// of the straight airs, the half folded; of the spins, those with a grab when there is time; of the flips, the forward; how
        /// often a rider keeps to his own grab and his own way round, and how often he pushes the board round
        /// </summary>
        const double Tucks = 0.45, SpinGrabs = 0.35, BigSpinGrabs = 0.65, Fronts = 0.3, OwnGrab = 0.65, OwnWay = 0.85, Tweaks = 0.4;

        /// <summary>he has the skill for it, and the jump the size and the time</summary>
        public static bool Can(ParkTrickKind kind, double skill, double time, JumpSize size)
        {
            var k = Kinds[(int)kind];
            return skill >= k.skill && time >= k.time && size >= k.size;
        }

        /// <summary>
        /// One for a rider this good on a flight this long, `far` through his run (0 to 1): he starts easy and keeps the big ones for
        /// the end. Not what he did himself on the jump before or what `seen`, the last anybody did, was, if a second try gives another
        /// </summary>
        public static ParkTrick Pick(ParkFlair who, double skill, double time, JumpSize size, double far, ParkTrick own,
            ParkTrick seen, Rng rng)
        {
            var trick = Draw(who, skill, time, size, far, rng);
            return trick.Same(own) || trick.Same(seen) ? Draw(who, skill, time, size, far, rng) : trick;
        }

        public bool Same(ParkTrick o) => Kind != ParkTrickKind.Straight && Kind == o.Kind && Air == o.Air && Flip == o.Flip;

        static double Often(ParkTrickKind kind, ParkFlair who, double far)
        {
            double often = Kinds[(int)kind].often * Tastes[(int)who.Taste][(int)kind];
            return kind >= ParkTrickKind.OneAndHalf ? often * (0.4 + 1.2 * far) : often;
        }

        static ParkTrick Draw(ParkFlair who, double skill, double time, JumpSize size, double far, Rng rng)
        {
            double sum = 0;
            foreach (var k in Kinds) if (Can(k.kind, skill, time, size)) sum += Often(k.kind, who, far);
            double left = rng.next() * sum;
            var pick = Kinds[0];
            foreach (var k in Kinds)
            {
                if (!Can(k.kind, skill, time, size)) continue;
                pick = k;
                if ((left -= Often(k.kind, who, far)) < 0) break;
            }
            // as many draws whatever he does, so one trick more or less moves nobody else's
            double hold = rng.next(), own = rng.next(), other = rng.next(), way = rng.next(), longs = rng.next(), early = rng.next();
            double tweaks = rng.next(), round = rng.next();
            bool right = way < OwnWay == who.Right;
            var grab = own < OwnGrab ? who.Grab : ParkAir.Indy + (int)(3 * other);
            // a short hold or a long one, early or late, in the time there is
            double spare = Math.Max(0, time - ParkBody.GrabS), idle = 0.8 * (1 - longs) * spare;
            double reaches = ParkBody.SoonestS + idle * early, letsGo = ParkBody.LetGoS + idle * (1 - early);
            double tweak = tweaks < Tweaks ? Math.Min(40, 45 * spare) * (0.5 + 0.5 * round) * (tweaks < Tweaks / 2 ? -1 : 1) : 0;
            switch (pick.kind)
            {
                case ParkTrickKind.Straight:
                    return new ParkTrick(pick.kind, hold < Tucks ? ParkAir.Tucked : ParkAir.Open, tweak: tweak);
                case ParkTrickKind.Grab: return new ParkTrick(pick.kind, grab, 0, 0, reaches, letsGo, tweak);
                case ParkTrickKind.Flip: return new ParkTrick(pick.kind, ParkAir.Balled, 0, way < Fronts ? pick.turn : -pick.turn);
            }
            int spin = right ? pick.turn : -pick.turn;
            return time > ParkBody.GrabS && hold < (pick.turn > 360 ? BigSpinGrabs : SpinGrabs)
                ? new ParkTrick(pick.kind, grab, spin, 0, reaches, letsGo)
                : new ParkTrick(pick.kind, right ? ParkAir.Right : ParkAir.Left, spin);
        }

        /// <summary>
        /// how much of the turn is behind him `t` s into a flight of `whole` s: it starts at the lip, runs even, and slows as he opens
        /// up, done when his legs reach for the snow
        /// </summary>
        public static double Share(double t, double whole)
        {
            const double starts = 0.12, slows = 0.35, top = 1 / (1 - (starts + slows) / 2);
            double u = t / (whole - ParkBody.FeelS);
            if (u <= 0) return 0;
            if (u >= 1) return 1;
            if (u < starts) return top * u * u / (2 * starts);
            return u < 1 - slows ? top * (u - starts / 2) : 1 - top * (1 - u) * (1 - u) / (2 * slows);
        }

        /// <summary>how far round, over and to the left he is `t` s into `whole` (deg); a pushed board comes up on that side</summary>
        public (double turned, double flipped, double tipped) At(double t, double whole)
        {
            double share = Share(t, whole), pushed = Pushed(t, whole);
            return (Spin * share + pushed, Flip * share, pushed / 2);
        }

        /// <summary>how far the board is pushed round then (deg): out once he has hold of it, and back as he lets go</summary>
        public double Pushed(double t, double whole)
        {
            double u = (t - Reaches) / (whole - LetsGo - Reaches);
            return Tweak == 0 || u <= 0 || u >= 1 ? 0 : Tweak * Geom2D.SmoothStep(u, 0, 0.45) * (1 - Geom2D.SmoothStep(u, 0.6, 1));
        }
    }
}
