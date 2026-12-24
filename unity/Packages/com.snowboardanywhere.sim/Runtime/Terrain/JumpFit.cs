using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A jump of a size built for the speed its run-in gives, as a park crew shapes one: the rider who points it down the line
    /// lands on the landing with room below him, and one who took a light speed check still clears the knuckle. An engineered
    /// landing catches every speed up to the design speed (McNeil et al. 2012, docs/research/takeoff-physics.md).
    /// </summary>
    internal static class JumpFit
    {
        /// <summary>what a light speed check costs (m/s), and how much faster than pointing it still lands (a share)</summary>
        const double LightCheck = 2.5, Over = 1.12;
        /// <summary>how much faster than what clears the knuckle the pointed run is at least</summary>
        const double ClearBy = 1.05;
        /// <summary>how far down the landing the pointed run comes down at most, a share of its length</summary>
        const double FlowDown = 0.7;
        /// <summary>the flattest lip (deg): McNeil's built jump on a 17 deg hill</summary>
        const double LeastLip = 10;
        /// <summary>the most the run-in's curve presses on a rider at the flow speed, over his weight (g)</summary>
        const double Pull = 2;
        /// <summary>the hardest the pointed run should come down, as a drop onto the flat (m): a rider's legs take 1.5</summary>
        const double SoftFall = 2;
        /// <summary>the longest landing (m), and the gentlest (deg)</summary>
        const double MostLanding = 40, LeastLanding = 12;
        /// <summary>the room a flight keeps over the crown, a share of it (<see cref="JumpShape"/>'s RollRoom)</summary>
        const double RollRoom = 0.025;
        /// <summary>what a landing longer than the speeds need counts against it (a share of the speed it could take over them)</summary>
        const double Spare = 0.3;
        /// <summary>what a lip flatter than the speed asks for counts against it: it costs the size its height</summary>
        const double Flatter = 4;
        /// <summary>what each metre a lip stands off the height asked for counts: many lips take the same speeds about as well</summary>
        const double OffLip = 1;
        const int SampleMost = 100, PerMetre = 2;
        const double G = 9.81, D2R = Math.PI / 180;

        /// <summary>
        /// The build numbers for `size` on a hill of `hillDeg` where a rider reaches the run-in's start at `flow` m/s (over the
        /// map), at most `room` m long. `stray` is how far the ground at a distance down the line lies over the even hill. Where
        /// nothing takes every speed, what comes nearest. Of shapes that take them about as well, the one whose lip is nearest
        /// `lipHeight` m over the hill (NaN: any).
        /// </summary>
        public static JumpSpec For(JumpSize size, double hillDeg, double flow, double room, Func<double, double> stray,
            double lipHeight = double.NaN)
        {
            var at = new double[SampleMost * PerMetre + 2]; // read over and over, and the ground is slow to ask
            for (int i = 0; i < at.Length; i++) at[i] = stray(i / (double)PerMetre);
            stray = s =>
            {
                double u = Math.Max(0, Math.Min(s, SampleMost)) * PerMetre;
                int i = (int)u;
                return at[i] + (at[i + 1] - at[i]) * (u - i);
            };
            JumpSpec best = null;
            double least = double.PositiveInfinity;
            // slow ground wants a flatter lip than the size's: a steep one sends a slow rider up, to fall as far
            foreach (double kick in new[] { 1, 0.8, 0.6 })
                Search(size, kick, hillDeg, flow, room, stray, lipHeight, ref best, ref least);
            return best ?? JumpSpec.For(size);
        }

        static void Search(JumpSize size, double kick, double hillDeg, double flow, double room, Func<double, double> stray,
            double lipHeight, ref JumpSpec best, ref double least)
        {
            JumpSpec usual = JumpSpec.For(size), own = JumpSpec.For(size);
            double lip = Math.Max(flow, 1);
            for (int pass = 0; pass < 3; pass++) // the lip's angle for the speed at it, which its height changes
            {
                own.LipDeg = Math.Max(LeastLip, Math.Min(kick * usual.LipDeg, Math.Atan(usual.Climb / (lip * usual.LipBoost)) / D2R));
                // a flatter lip costs less of the speed, so it gives less back
                double flat = Math.Tan(own.LipDeg * D2R) / Math.Tan(usual.LipDeg * D2R);
                own.LipBoost = 1 + (usual.LipBoost - 1) * Math.Max(0.05, 1 - 2 * (1 - flat));
                own.Transition = Math.Max(usual.Transition, lip * lip / (Pull * G));
                if (JumpProfile.Outline.Of(own, hillDeg) is JumpProfile.Outline o) lip = Math.Max(1, AtLip(own, o, hillDeg, flow, stray));
            }
            for (double table = own.Table; table >= own.MinTable - 1e-9; table -= 0.5)
                for (double down = own.LandingDeg; down >= Math.Max(hillDeg + JumpProfile.SteepMargin, LeastLanding); down -= 1)
                    for (double length = own.MinLanding; length <= MostLanding; length += 0.5)
                    {
                        var spec = own.With(table, down, length);
                        if (!(JumpProfile.Outline.Of(spec, hillDeg) is JumpProfile.Outline o)) break; // no taller takeoff to stand it on
                        if (o.RunIn + o.Face + table + o.Roll + length + o.RunOut > room && best != null) break;
                        double miss = Miss(spec, o, hillDeg, flow, stray) + Flatter * (1 - kick);
                        if (!double.IsNaN(lipHeight)) miss += OffLip * Math.Abs(o.Lip - lipHeight);
                        if (miss >= least) continue;
                        least = miss;
                        best = spec;
                    }
        }

        /// <summary>how far (m/s) the landing's speeds fall short of the ones that arrive, the pointed run's weighing most</summary>
        static double Miss(JumpSpec spec, JumpProfile.Outline o, double hillDeg, double flow, Func<double, double> stray)
        {
            double lip = o.RunIn + o.Face, crown = lip + spec.Table, top = crown + o.Roll, foot = top + o.Landing;
            double hill = Math.Tan(hillDeg * D2R);
            double slope = Math.Tan(spec.LipDeg * D2R) + stray(lip + 0.5) - stray(lip - 0.5);
            double To(double s, double height, double over = 0) =>
                JumpGlide.LipSpeed(s - lip, height - o.Lip - hill * (s - lip) + stray(s) - stray(lip) + over, slope, spec.LipBoost);
            double clear = Math.Max(To(top, o.Top), To(crown, o.Crown, RollRoom * (top - lip)));
            double pointed = AtLip(spec, o, hillDeg, flow, stray), light = AtLip(spec, o, hillDeg, flow - LightCheck, stray);
            double low = To(top + FlowDown * o.Landing, o.Top + FlowDown * (o.Foot - o.Top)), end = To(foot, o.Foot);
            if (double.IsNaN(clear) || double.IsNaN(low) || double.IsNaN(end)) return double.PositiveInfinity;
            return 10 * Math.Max(0, ClearBy * clear - pointed) + 3 * Math.Max(0, pointed - low) + Math.Max(0, Over * pointed - end)
                + 3 * Math.Max(0, clear - light) + 2 * Math.Max(0, Fall(Math.Max(pointed, ClearBy * clear) * spec.LipBoost) - SoftFall)
                + Spare * Math.Max(0, end - Over * pointed);

            // how far a drop onto the flat would hit as hard: the flight onto the straight landing's line, its speed into it
            double Fall(double v)
            {
                double line = Math.Tan(spec.LandingDeg * D2R);
                double start = o.Top - o.Lip - hill * (top - lip) + stray(top) - stray(lip) + line * (top - lip);
                double b = slope + line, t = (b * v + Math.Sqrt(Math.Max(0, b * b * v * v - 2 * G * start))) / G;
                double into = (v * -line - (slope * v - G * t)) * Math.Cos(spec.LandingDeg * D2R);
                return into * into / (2 * G);
            }
        }

        static double AtLip(JumpSpec spec, JumpProfile.Outline o, double hillDeg, double start, Func<double, double> stray)
        {
            double lip = o.RunIn + o.Face;
            return JumpGlide.ToLip(Math.Max(0, start), hillDeg, spec.LipDeg, o.Lip - Math.Tan(hillDeg * D2R) * lip + stray(lip), lip);
        }
    }
}
