using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>what a park rider does over a jump, the hardest last</summary>
    public enum ParkTrickKind { Straight, Grab, Half, Full, OneAndHalf, Flip, Double }

    /// <summary>
    /// One trick over a jump: how he holds himself, and how far round he turns and flips. The flight decides it, so every turn is
    /// finished before the snow comes, and it is worked out from the time in the air alone: the frame rate changes nothing.
    /// </summary>
    public readonly struct ParkTrick
    {
        public readonly ParkTrickKind Kind;
        public readonly ParkAir Air;
        /// <summary>all the way he turns (deg, + to his right) and flips (deg, + forward)</summary>
        public readonly int Spin, Flip;

        public ParkTrick(ParkTrickKind kind, ParkAir air, int spin = 0, int flip = 0)
        {
            Kind = kind; Air = air; Spin = spin; Flip = flip;
        }

        /// <summary>
        /// each kind: how often the best rider over a big jump does it, how far round it goes (deg), and the skill, the flight (s)
        /// and the jump it asks for. The harder, the rarer; the shares are taste
        /// </summary>
        static readonly (ParkTrickKind kind, double often, int turn, double skill, double time, JumpSize size)[] Kinds =
        {
            (ParkTrickKind.Straight, 28, 0, 0, 0, JumpSize.Small),
            (ParkTrickKind.Grab, 26, 0, 0.35, ParkBody.GrabS, JumpSize.Small),
            (ParkTrickKind.Half, 15, 180, 0.45, 0.75, JumpSize.Medium),
            (ParkTrickKind.Full, 13, 360, 0.55, 0.95, JumpSize.Medium),
            (ParkTrickKind.OneAndHalf, 8, 540, 0.75, 1.15, JumpSize.Large),
            (ParkTrickKind.Flip, 6, 360, 0.85, 1.3, JumpSize.Large),
            (ParkTrickKind.Double, 3.5, 720, 0.88, 1.4, JumpSize.Large),
        };
        /// <summary>
        /// of the straight airs, the half folded; of the spins, those with a grab when there is time; of the flips, the forward
        /// </summary>
        const double Tucks = 0.45, SpinGrabs = 0.35, BigSpinGrabs = 0.65, Fronts = 0.3;

        /// <summary>he has the skill for it, and the jump the size and the time</summary>
        public static bool Can(ParkTrickKind kind, double skill, double time, JumpSize size)
        {
            var k = Kinds[(int)kind];
            return skill >= k.skill && time >= k.time && size >= k.size;
        }

        /// <summary>
        /// one for a rider this good on a flight this long; not the one `last` seen, if the second try gives another
        /// </summary>
        public static ParkTrick Pick(double skill, double time, JumpSize size, ParkTrick last, Rng rng)
        {
            var trick = Draw(skill, time, size, rng);
            return trick.Kind != ParkTrickKind.Straight && trick.Same(last) ? Draw(skill, time, size, rng) : trick;
        }

        bool Same(ParkTrick o) => Kind == o.Kind && Air == o.Air && Flip == o.Flip;

        static ParkTrick Draw(double skill, double time, JumpSize size, Rng rng)
        {
            double sum = 0;
            foreach (var k in Kinds) if (Can(k.kind, skill, time, size)) sum += k.often;
            double left = rng.next() * sum;
            var pick = Kinds[0];
            foreach (var k in Kinds)
            {
                if (!Can(k.kind, skill, time, size)) continue;
                pick = k;
                if ((left -= k.often) < 0) break;
            }
            double way = rng.next(), hold = rng.next();
            var grab = (ParkAir)((int)ParkAir.Indy + (int)(3 * rng.next()));
            switch (pick.kind)
            {
                case ParkTrickKind.Straight: return new ParkTrick(pick.kind, hold < Tucks ? ParkAir.Tucked : ParkAir.Open);
                case ParkTrickKind.Grab: return new ParkTrick(pick.kind, grab);
                case ParkTrickKind.Flip: return new ParkTrick(pick.kind, ParkAir.Balled, 0, way < Fronts ? pick.turn : -pick.turn);
            }
            bool right = way < 0.5, grabs = time > ParkBody.GrabS && hold < (pick.turn > 360 ? BigSpinGrabs : SpinGrabs);
            return new ParkTrick(pick.kind, grabs ? grab : right ? ParkAir.Right : ParkAir.Left, right ? pick.turn : -pick.turn);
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
    }
}
