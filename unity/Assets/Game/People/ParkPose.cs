using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The poses a park rider goes through over a jump. The grabs, on a board and on skis: the rear hand to the toe edge, or the right
    /// hand to its own ski (safety); the front hand to the heel edge, or the left to its own; the front hand to the toe edge, or the
    /// left across to the other ski. Left and Right: head and shoulders turned ahead of a spin that way; WindLeft and WindRight: folded on
    /// the run-in with them turned against it, to throw into it
    /// </summary>
    public enum ParkPose { Ride, Crouch, Air, Land, Indy, Melon, Mute, Left, Right, WindLeft, WindRight }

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
        /// seconds: folding down before the lip, opening off it, a grab's reach and how long before the landing he lets go at the
        /// latest, legs reaching for the snow, how long they stay bent, and standing up again
        /// </summary>
        public const double FoldS = 0.55, OpenS = 0.25, ReachS = 0.2, LetGoS = 0.32, FeelS = 0.15, BentS = 0.2, RiseS = 0.45;
        /// <summary>the soonest after the lip he reaches for a grab, and the shortest flight with time for one (s)</summary>
        public const double SoonestS = 0.13, GrabS = SoonestS + ReachS + 0.07 + LetGoS;

        public readonly ParkPose From, To;
        public readonly int Step;

        /// <summary>every body a jump goes through but plain riding, whatever the trick</summary>
        public static IEnumerable<ParkBody> All()
        {
            var all = new HashSet<ParkBody>();
            for (var air = ParkAir.Open; air <= ParkAir.Right; air++)
                for (int spin = -1; spin <= 1; spin++)
                    if (air >= ParkAir.Left ? spin == (air == ParkAir.Left ? -1 : 1) : spin == 0 || air >= ParkAir.Indy)
                        all.UnionWith(Through(air, spin));
            return all;
        }

        /// <summary>those of one trick, for baking them before he gets to the lip; `spin`: + to his right</summary>
        public static HashSet<ParkBody> Through(ParkAir air, int spin)
        {
            var bodies = new HashSet<ParkBody>();
            void Blend(ParkPose from, ParkPose to)
            {
                for (int step = 0; step <= Steps; step++)
                {
                    var body = new ParkBody(from, to, (double)step / Steps);
                    if (body.To != ParkPose.Ride) bodies.Add(body);
                }
            }
            ParkPose low = Low(spin), held = Held(air);
            Blend(ParkPose.Ride, low);
            Blend(low, air >= ParkAir.Left ? held : ParkPose.Air);
            if (held != ParkPose.Air) Blend(held, ParkPose.Air);
            Blend(ParkPose.Air, ParkPose.Land);
            Blend(ParkPose.Land, ParkPose.Ride);
            return bodies;
        }

        /// <summary>folded on the run-in, wound up for a spin</summary>
        static ParkPose Low(int spin) => spin == 0 ? ParkPose.Crouch : spin < 0 ? ParkPose.WindLeft : ParkPose.WindRight;

        static ParkPose Held(ParkAir air) => air < ParkAir.Indy ? ParkPose.Air : ParkPose.Indy + (air - ParkAir.Indy);

        ParkBody(ParkPose from, ParkPose to, double share)
        {
            int step = (int)Math.Round(Steps * Math.Max(0, Math.Min(1, share)));
            // one body, one key: the way back from a pose goes through the same bodies, and at either end it is the pose alone
            if (from > to) { (from, to) = (to, from); step = Steps - step; }
            From = step == Steps ? to : from;
            To = step == 0 ? from : to;
            Step = From == To ? 0 : step;
        }

        /// <summary>
        /// on the snow with the lip `toLip` s away (infinite: no jump), `since` s after the last landing; `spin`: the way he will
        /// turn off it, + to his right
        /// </summary>
        public static ParkBody OnSnow(double toLip, double since, int spin = 0)
        {
            if (toLip < FoldS) return new ParkBody(ParkPose.Ride, Low(spin), 1.25 * (1 - toLip / FoldS));
            return new ParkBody(ParkPose.Land, ParkPose.Ride, (since - BentS) / RiseS);
        }

        /// <summary>`t` s into a flight of `whole` s</summary>
        public static ParkBody InAir(double t, double whole, ParkTrick trick)
        {
            var low = Low(trick.Spin);
            double left = whole - t;
            if (left < FeelS) return new ParkBody(ParkPose.Air, ParkPose.Land, 1 - left / FeelS);
            // however early he lets go he takes no longer over it
            double opens = (trick.LetsGo - left) / (LetGoS - FeelS);
            switch (trick.Air)
            {
                case ParkAir.Open: return new ParkBody(low, ParkPose.Air, t / OpenS);
                case ParkAir.Tucked: return new ParkBody(low, ParkPose.Air, opens < 0 ? Math.Min(0.5, t / OpenS) : 0.5 + opens / 2);
                case ParkAir.Balled: return new ParkBody(low, ParkPose.Air, opens);
            }
            var held = Held(trick.Air);
            if (opens > 0) return new ParkBody(held, ParkPose.Air, opens);
            if (trick.Air >= ParkAir.Left) return new ParkBody(low, held, t / OpenS);
            double open = Math.Min(OpenS, trick.Reaches);
            if (t < trick.Reaches) return new ParkBody(low, ParkPose.Air, t / open);
            return new ParkBody(ParkPose.Air, held, (t - trick.Reaches) / ReachS);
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
