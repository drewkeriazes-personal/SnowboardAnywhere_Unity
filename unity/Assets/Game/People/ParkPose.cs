using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The poses a park rider goes through over a jump. The grabs, on a board and on skis: the rear hand to the toe edge, or the right
    /// hand to its own ski (safety); the front hand to the heel edge, or the left to its own; the front hand to the toe edge, or the
    /// left across to the other ski. Left and Right: head and shoulders turned ahead of a spin that way
    /// </summary>
    public enum ParkPose { Ride, Crouch, Air, Land, Indy, Melon, Mute, Left, Right }

    /// <summary>
    /// how he holds himself in the air: opened up, half folded, folded right up for a flip, or in a pose of <see cref="ParkPose"/>
    /// </summary>
    public enum ParkAir { Open, Tucked, Balled, Indy, Melon, Mute, Left, Right }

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
                    (ParkPose.Ride, ParkPose.Land),
                    (ParkPose.Air, ParkPose.Indy), (ParkPose.Air, ParkPose.Melon), (ParkPose.Air, ParkPose.Mute),
                    (ParkPose.Crouch, ParkPose.Left), (ParkPose.Air, ParkPose.Left),
                    (ParkPose.Crouch, ParkPose.Right), (ParkPose.Air, ParkPose.Right),
                };
                foreach (var (from, to) in blends)
                    for (int step = 1; step < Steps; step++) yield return new ParkBody(from, to, (double)step / Steps);
                for (var pose = ParkPose.Crouch; pose <= ParkPose.Right; pose++) yield return new ParkBody(pose, pose, 0);
            }
        }

        ParkBody(ParkPose from, ParkPose to, double share)
        {
            int step = (int)Math.Round(Steps * Math.Max(0, Math.Min(1, share)));
            // one body, one key: the way back from a pose goes through the same bodies, and at either end it is the pose alone
            if (from > to) { (from, to) = (to, from); step = Steps - step; }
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
            double left = whole - t, opens = (LetGoS - left) / (LetGoS - FeelS);
            if (left < FeelS) return new ParkBody(ParkPose.Air, ParkPose.Land, 1 - left / FeelS);
            switch (style)
            {
                case ParkAir.Open: return new ParkBody(ParkPose.Crouch, ParkPose.Air, t / OpenS);
                case ParkAir.Tucked:
                    return new ParkBody(ParkPose.Crouch, ParkPose.Air, left > LetGoS ? Math.Min(0.5, t / OpenS) : 0.5 + opens / 2);
                case ParkAir.Balled: return new ParkBody(ParkPose.Crouch, ParkPose.Air, opens);
            }
            var pose = ParkPose.Indy + (style - ParkAir.Indy);
            if (left < LetGoS) return new ParkBody(pose, ParkPose.Air, opens);
            if (style >= ParkAir.Left) return new ParkBody(ParkPose.Crouch, pose, t / OpenS);
            if (t < OpenS) return new ParkBody(ParkPose.Crouch, ParkPose.Air, t / OpenS);
            return new ParkBody(ParkPose.Air, pose, (t - OpenS) / ReachS);
        }

        /// <summary>the grab he is in or on his way to or from, and how much of it is there (0: none)</summary>
        public ParkPose Grabs(out double share)
        {
            share = To < ParkPose.Indy || To > ParkPose.Mute ? 0 : From == To ? 1 : (double)Step / Steps;
            return To;
        }

        public bool Equals(ParkBody o) => From == o.From && To == o.To && Step == o.Step;
        public override bool Equals(object o) => o is ParkBody b && Equals(b);
        public override int GetHashCode() => ((int)From * 16 + (int)To) * 8 + Step;
        public override string ToString() => From == To ? From.ToString() : $"{From} to {To} {Step}/{Steps}";
    }
}
