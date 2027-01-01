using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>How a run ridden again from its inputs compares with what was recorded.</summary>
    public sealed class ResimResult
    {
        public int Steps { get; internal set; }
        /// <summary>the furthest he was from the recorded path (m), when (s, the recording's clock), and how far at the end</summary>
        public double Worst { get; internal set; }
        public double WorstAt { get; internal set; }
        public double End { get; internal set; }
        /// <summary>the recorded samples compared</summary>
        public int Compared { get; internal set; }
        /// <summary>the first trick or fall that differs, or null</summary>
        public string Differs { get; internal set; }
        /// <summary>
        /// where a part carried on from the one before, what of the rider was not as recorded: the first names what the
        /// inputs do not explain (a random number, a clock)
        /// </summary>
        public IReadOnlyList<string> Drift { get; internal set; }
        /// <summary>some of it is not promised to ride the same (<see cref="RunPart.Unheld"/>)</summary>
        public bool Unheld { get; internal set; }

        /// <summary>it was ridden on other physics numbers (<see cref="RunRecording.TuningId"/>), so it is another run now</summary>
        public bool OtherTuning { get; internal set; }

        /// <summary>within 5 cm all the way, with the same tricks and falls</summary>
        public bool Same => Worst <= 0.05 && Differs == null && Drift.Count == 0;

        public override string ToString() => FormattableString.Invariant(
            $"{Steps} steps, {Compared} samples: {Worst * 100:F2} cm off at the most (at {WorstAt:F2} s), {End * 100:F2} cm at the end; ")
            + (Differs ?? "the same tricks and falls") + (Drift.Count > 0 ? "; drifted in " + string.Join(", ", Drift) : "")
            + (Unheld ? "; over snow the log does not hold" : "") + (OtherTuning ? "; on other physics numbers" : "");
    }

    /// <summary>
    /// A run ridden again from its inputs, with no clock, device or frame: the same steps on the same ground give the same
    /// run. On other physics numbers they give another one, so the recorded samples stay what a replay shows.
    /// </summary>
    public static class Resim
    {
        /// <summary>
        /// Rides `run` on `r`, a rider on the ground, rails and pipes it was recorded on, and compares it with `path` (its
        /// samples, on the same clock; null: none). `before` runs ahead of each step, for the ground to be loaded under him.
        /// `ground` as in <see cref="RunLog"/>: its day is set to the run's.
        /// </summary>
        public static ResimResult Run(RunRecording run, Rider r, IReadOnlyList<GhostSample> path = null, Action<Rider> before = null,
            DemGround ground = null)
        {
            ground ??= r.Pack as DemGround;
            var result = new ResimResult { OtherTuning = run.OtherNumbers };
            var drift = new List<string>();
            var happened = new List<NewsAt>();
            var input = new Input();
            int step = 0, sample = 0;
            void Trick(string name) => happened.Add(new NewsAt(step, false, name));
            void Fell(FallReason why) => happened.Add(new NewsAt(step, true, why.ToString()));
            var bare = r.SnowPatch;
            r.TrickLanded += Trick;
            r.Fell += Fell;
            try
            {
                bool first = true;
                foreach (var part in run.Parts)
                {
                    if (first || !part.Continues) RiderState.Put(part.State, r);
                    else if (drift.Count == 0) drift.AddRange(RiderState.Differences(part.State, RiderState.Of(r)));
                    first = false;
                    var laid = part.Path is PathAt at ? new GhostPatch(at.Ability, at.Samples) : null;
                    r.SnowPatch = laid ?? bare;
                    result.Unheld |= part.Unheld;
                    happened.Clear();
                    int day = 0, nudge = 0;
                    for (step = 0; step < part.Inputs.Count; step++)
                    {
                        for (; day < part.Day.Count && part.Day[day].Step <= step; day++) part.Day[day].To(r.SnowWorld, ground);
                        for (; nudge < part.Nudges.Count && part.Nudges[nudge].Step <= step; nudge++)
                            part.Nudges[nudge].To(r);
                        part.Inputs[step].To(input);
                        r.Boost = part.Inputs[step].Boost;
                        if (laid != null) laid.Steps = part.Path.Value.Step + step;
                        before?.Invoke(r);
                        r.Update(Tuning.Step, input);
                        result.Steps++;
                        double t = part.Start + (step + 1) * Tuning.Step;
                        if (path != null) sample = Compare(result, r, path, sample, t);
                    }
                    result.Differs ??= FirstDifference(part, happened);
                }
            }
            finally
            {
                r.SnowPatch = bare;
                r.TrickLanded -= Trick;
                r.Fell -= Fell;
            }
            result.Drift = drift;
            return result;
        }

        /// <summary>the samples taken as this step ended against where he is; the next one to compare</summary>
        static int Compare(ResimResult to, Rider r, IReadOnlyList<GhostSample> path, int at, double t)
        {
            const double Half = Tuning.Step / 2;
            while (at < path.Count && path[at].t < t - Half) at++; // before the run, or on a lift
            for (; at < path.Count && path[at].t <= t + Half; at++)
            {
                var s = path[at];
                double off = Math.Sqrt((r.X - s.x) * (r.X - s.x) + (r.Y - s.y) * (r.Y - s.y) + (r.Z - s.z) * (r.Z - s.z));
                // a NaN is as far off as can be
                if (!(off <= to.Worst)) { to.Worst = double.IsNaN(off) ? double.PositiveInfinity : off; to.WorstAt = t; }
                to.End = off;
                to.Compared++;
            }
            return at;
        }

        static string FirstDifference(RunPart part, List<NewsAt> now)
        {
            for (int i = 0; i < Math.Max(part.News.Count, now.Count); i++)
            {
                if (i >= now.Count) return $"{part.News[i]} did not happen";
                if (i >= part.News.Count) return $"{now[i]} was not recorded";
                if (!part.News[i].Equals(now[i])) return $"{now[i]}, recorded: {part.News[i]}";
            }
            return null;
        }
    }
}
