using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The day as the sim reads it, from a step on: <see cref="SnowWorld"/>, and the bumps and the snowpack of the ground. The
    /// game moves them between frames.
    /// </summary>
    public readonly struct DayAt
    {
        public const int Numbers = 13;
        const int Pack = 9;

        public readonly int Step;
        internal readonly double[] Values;
        internal DayAt(int step, double[] values) { Step = step; Values = values; }

        /// <summary>the day now into `v`; `ground` null: a ground with no day of its own</summary>
        internal static void Read(SnowWorld w, DemGround ground, double[] v)
        {
            v[0] = w.hour; v[1] = w.storm; v[2] = w.newSnow; v[3] = w.zLow; v[4] = w.zHigh; v[5] = (int)w.day;
            v[6] = ground?.mogulScale ?? 1; v[7] = ground?.mogulCreep ?? 0; v[8] = ground?.Afternoon ?? 0;
            var snow = ground?.Snow;
            v[Pack] = snow?.@base ?? double.NaN; v[10] = snow?.fresh ?? 0; v[11] = snow?.sun ?? 0; v[12] = snow?.@override ?? double.NaN;
        }

        internal void To(SnowWorld w, DemGround ground)
        {
            var v = Values;
            w.hour = v[0]; w.storm = v[1]; w.newSnow = v[2]; w.zLow = v[3]; w.zHigh = v[4]; w.day = (SnowDay)(int)v[5];
            if (ground == null) return;
            ground.setMoguls(v[6], v[7]);
            ground.SetAfternoon(v[8]);
            double? all = double.IsNaN(v[12]) ? (double?)null : v[12];
            ground.Snow = double.IsNaN(v[Pack]) ? null : new SnowpackState { @base = v[Pack], fresh = v[10], sun = v[11], @override = all };
        }

        internal bool Same(double[] v) => Alike(v, 0);
        internal bool SameSnowpack(double[] v) => Alike(v, Pack);

        bool Alike(double[] v, int from)
        {
            for (int i = from; i < Numbers; i++) if (!v[i].Equals(Values[i])) return false; // NaN is itself here
            return true;
        }
    }

    /// <summary>
    /// his speed or his place on the map changed between two steps by something other than him (a lift's zone slowing him,
    /// another rider he touches), before `Step`
    /// </summary>
    public readonly struct NudgeAt
    {
        public readonly int Step;
        public readonly double X, Y, Vx, Vy, Vz;
        public NudgeAt(int step, Rider r) : this(step, r.X, r.Y, r.Vx, r.Vy, r.Vz) { }
        public NudgeAt(int step, double x, double y, double vx, double vy, double vz)
        {
            Step = step; X = x; Y = y; Vx = vx; Vy = vy; Vz = vz;
        }
        internal void To(Rider r) { r.X = X; r.Y = Y; r.Vx = Vx; r.Vy = Vy; r.Vz = Vz; }
    }

    /// <summary>the Challenge ghost's path under him as a part starts: whose, and how many steps old its run is</summary>
    public readonly struct PathAt
    {
        public readonly GhostAbility Ability;
        public readonly int Step;
        internal readonly GhostSample[] Samples;
        internal PathAt(GhostPatch p) : this(p.Ability, p.Samples, p.Steps) { }
        internal PathAt(GhostAbility ability, GhostSample[] samples, int step) { Ability = ability; Samples = samples; Step = step; }
    }

    /// <summary>a trick landed (its name) or a fall (its reason) on `Step`</summary>
    public readonly struct NewsAt : IEquatable<NewsAt>
    {
        public readonly int Step;
        public readonly bool Fall;
        public readonly string What;
        public NewsAt(int step, bool fall, string what) { Step = step; Fall = fall; What = what; }
        public bool Equals(NewsAt o) => Step == o.Step && Fall == o.Fall && What == o.What;
        public override bool Equals(object o) => o is NewsAt n && Equals(n);
        public override int GetHashCode() => Step ^ What.GetHashCode();
        public override string ToString() => $"{(Fall ? "fell: " : "")}{What} at step {Step}";
    }

    /// <summary>A stretch of a run: the rider as it starts, then his input on each step.</summary>
    public sealed class RunPart
    {
        /// <summary>the recording's clock as it starts (s), as <see cref="Replay.t"/> counts</summary>
        public double Start { get; internal set; }
        /// <summary>it carries straight on from the part before: its state is a check, not a new start</summary>
        public bool Continues { get; internal set; }
        /// <summary>
        /// the snow under him came from what no log holds (tree wells in falling snow, a ghost's path in an old file): this
        /// part is not promised to ride the same
        /// </summary>
        public bool Unheld { get; internal set; }
        /// <summary>the ghost's path he rides, a step older on each of his; null: none</summary>
        public PathAt? Path { get; internal set; }
        /// <summary>him as it starts (<see cref="RiderState"/>)</summary>
        public JObject State { get; internal set; }
        internal readonly List<StepInput> Inputs = new List<StepInput>();
        /// <summary>the first is at step 0</summary>
        internal readonly List<DayAt> Day = new List<DayAt>();
        internal readonly List<NudgeAt> Nudges = new List<NudgeAt>();
        internal readonly List<NewsAt> News = new List<NewsAt>();

        public IReadOnlyList<StepInput> Steps => Inputs;
        /// <summary>the tricks landed and the falls, in order</summary>
        public IReadOnlyList<NewsAt> Happened => News;

        /// <summary>it as far as its first `steps` steps</summary>
        internal RunPart Upto(int steps)
        {
            var p = new RunPart { Start = Start, Continues = Continues, Unheld = Unheld, Path = Path, State = State };
            p.Inputs.AddRange(Inputs.GetRange(0, Math.Max(0, Math.Min(steps, Inputs.Count))));
            p.Day.AddRange(Day.FindAll(s => s.Step < p.Inputs.Count || s.Step == 0));
            p.Nudges.AddRange(Nudges.FindAll(n => n.Step < p.Inputs.Count));
            p.News.AddRange(News.FindAll(n => n.Step < p.Inputs.Count));
            return p;
        }
    }
}
