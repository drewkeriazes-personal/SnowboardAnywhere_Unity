using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>the poses a park rider goes through over a jump, each the player's own</summary>
    public enum ParkPose { Ride, Crouch, Air, Grab, Land }

    /// <summary>how he holds himself in the air: opened up, still half folded, or with a hand on the board</summary>
    public enum ParkAir { Open, Tucked, Grab }

    /// <summary>
    /// What a park rider's body does now: so many of <see cref="Steps"/> steps from one pose to the next. Steps and not a smooth blend,
    /// because the crowd draws baked meshes: every one of them is one more.
    /// </summary>
    public readonly struct ParkBody : IEquatable<ParkBody>
    {
        public const int Steps = 4;

        /// <summary>
        /// seconds: folding down before the lip, opening off it, a grab's reach and how long before the landing he lets go, legs
        /// reaching for the snow, how long they stay bent, and standing up again
        /// </summary>
        public const double FoldS = 0.55, OpenS = 0.25, ReachS = 0.25, LetGoS = 0.35, FeelS = 0.15, BentS = 0.2, RiseS = 0.45;
        /// <summary>a flight shorter than this has no time for a grab (s)</summary>
        public const double GrabS = 0.95;

        public readonly ParkPose From, To;
        public readonly int Step;

        /// <summary>every body a jump goes through but plain riding, for baking them ahead</summary>
        public static IEnumerable<ParkBody> All
        {
            get
            {
                (ParkPose, ParkPose)[] blends =
                {
                    (ParkPose.Ride, ParkPose.Crouch), (ParkPose.Crouch, ParkPose.Air), (ParkPose.Air, ParkPose.Land),
                    (ParkPose.Land, ParkPose.Ride),
                    (ParkPose.Air, ParkPose.Grab), (ParkPose.Grab, ParkPose.Air),
                };
                foreach (var (from, to) in blends)
                    for (int step = 1; step < Steps; step++) yield return new ParkBody(from, to, (double)step / Steps);
                foreach (var pose in new[] { ParkPose.Crouch, ParkPose.Air, ParkPose.Land, ParkPose.Grab })
                    yield return new ParkBody(pose, pose, 0);
            }
        }

        ParkBody(ParkPose from, ParkPose to, double share)
        {
            int step = (int)Math.Round(Steps * Math.Max(0, Math.Min(1, share)));
            // one body, one key: at either end it is the pose alone
            From = step == Steps ? to : from;
            To = step == 0 ? from : to;
            Step = From == To ? 0 : step;
        }

        /// <summary>on the snow with the lip `toLip` s away (infinite: no jump), `since` s after the last landing</summary>
        public static ParkBody OnSnow(double toLip, double since)
        {
            if (toLip < FoldS) return new ParkBody(ParkPose.Ride, ParkPose.Crouch, 1.25 * (1 - toLip / FoldS));
            return new ParkBody(ParkPose.Land, ParkPose.Ride, (since - BentS) / RiseS);
        }

        /// <summary>`t` s into a flight of `whole` s</summary>
        public static ParkBody InAir(double t, double whole, ParkAir style)
        {
            double left = whole - t;
            if (left < FeelS) return new ParkBody(ParkPose.Air, ParkPose.Land, 1 - left / FeelS);
            if (style == ParkAir.Tucked && left > LetGoS) return new ParkBody(ParkPose.Crouch, ParkPose.Air, Math.Min(0.5, t / OpenS));
            if (t < OpenS || style != ParkAir.Grab)
            {
                double open = style == ParkAir.Tucked ? 1 - (left - FeelS) / (LetGoS - FeelS) / 2 : t / OpenS;
                return new ParkBody(ParkPose.Crouch, ParkPose.Air, open);
            }
            return left < LetGoS
                ? new ParkBody(ParkPose.Grab, ParkPose.Air, (LetGoS - left) / (LetGoS - FeelS))
                : new ParkBody(ParkPose.Air, ParkPose.Grab, (t - OpenS) / ReachS);
        }

        public bool Equals(ParkBody o) => From == o.From && To == o.To && Step == o.Step;
        public override bool Equals(object o) => o is ParkBody b && Equals(b);
        public override int GetHashCode() => ((int)From * 8 + (int)To) * 8 + Step;
        public override string ToString() => From == To ? From.ToString() : $"{From} to {To} {Step}/{Steps}";
    }
}
