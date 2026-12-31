using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A replay frame: the ghost fields plus what the pose needs (heading, velocity, lean, flip, squat, jump charge, on foot, hard
    /// carve, crash fall and side, the pump's hips, and what a trick adds).
    /// </summary>
    [JsonObject(MemberSerialization.OptIn)]
    public sealed class ReplaySample : GhostSample
    {
        [JsonProperty] public double hd, vx, vy, vz, ln, fl, sq, jc, on, hc, cf, cs;
        /// <summary>a key TS takes have none of: written only when it is not 0, and 0 when a take lacks it</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public double ph;
        /// <summary>null in a take from before it was kept, or one of plain riding</summary>
        public TrickPose trick;
        /// <summary>the trick's values as a file has them, beside the sample's own; held only while one is read or written</summary>
        [JsonExtensionData] Dictionary<string, JToken> _saved;

        [OnSerializing]
        void Writing(StreamingContext _) => _saved = trick?.Fields().ToDictionary(f => f.key, f => (JToken)f.value);

        [OnSerialized]
        void Written(StreamingContext _) => _saved = null;

        [OnDeserialized]
        void WasRead(StreamingContext _)
        {
            if (_saved == null) return;
            trick = TrickPose.Read(k => _saved.TryGetValue(k, out var v) ? GameJson.Num(v) ?? 0 : 0);
            _saved = null;
        }

        /// <summary>rider `r` now, stamped `t`, with his input's tuck and grab</summary>
        public static ReplaySample of(Rider r, bool tuck, double t, bool grab = false) => new ReplaySample
        {
            t = t, x = r.X, y = r.Y, z = r.Z, h = r.BoardYaw, lg = r.LateralG, e = r.EdgeAngle, f = flags(r, tuck),
            hd = r.Heading, vx = r.Vx, vy = r.Vy, vz = r.Vz, ln = r.Lean, fl = r.Flip, sq = r.Squat, jc = r.JumpCharge,
            on = r.IsOnFoot ? 1 : 0, hc = r.HardCarve, cf = r.CrashFall, cs = r.CrashSide, ph = r.Legs.Hips,
            trick = TrickPose.Of(r, grab),
        };

        /// <summary>a separate sample with the same fields</summary>
        public ReplaySample Copy()
        {
            var c = (ReplaySample)MemberwiseClone();
            c.trick = trick?.Copy();
            return c;
        }
    }

    /// <summary>
    /// FEAT-043: the session recording behind the replay viewer and the practice rewind (sim/Replay.ts). The rider is
    /// sampled at 20 Hz in the ghost format plus the pose fields; the last 20 minutes are kept.
    ///
    /// TS samples on the first frame at or after 0.05 s and drops the remainder, so the spacing follows the frame rate
    /// (0.067 s at 30 fps). This port samples on the sim's fixed step instead: the driver calls `step` from Rider.OnStep
    /// (only while the rider steps: not on a lift, as TS records), and every SAMPLE_STEPS-th step is a sample.
    /// </summary>
    public sealed class Replay
    {
        /// <summary>fixed steps between samples: 6 x 1/120 s = 0.05 s</summary>
        public const int SAMPLE_STEPS = 6;
        const int MAX = 24000;

        public readonly List<ReplaySample> samples = new List<ReplaySample>();
        /// <summary>the landings that went wrong, and when in the session (s)</summary>
        readonly List<(double t, Landing landing)> faults = new List<(double, Landing)>();
        /// <summary>session time recorded so far (s)</summary>
        public double t;
        readonly StepSampler sampler = new StepSampler(SAMPLE_STEPS);
        readonly ReplaySample cur = new ReplaySample { trick = new TrickPose() };

        // TS starts the timer full (acc = DT), so the first step records the starting pose
        public Replay() => sampler.RestartOnNextStep();

        // the rider fields a frame drives, saved and put back around a replay or rewind frame (TS FIELDS)
        bool overlaid;
        double sx, sy, sz, svx, svy, svz, sHeading, sBoardYaw, sLateralG, sEdge, sLean, sFlip, sSquat, sJumpCharge, sCrashed, sSpeed, sTurnRate, sHardCarve, sCrashFall, sCrashSide;
        bool sOnGround, sOnFoot, sSwitch, sGoofy;
        readonly double[] savedN = new double[3];
        TrickStash savedTrick;
        SkateState savedSkate;
        WeightAcross savedAcross;
        PumpLegs savedLegs;
        readonly PipeState savedPipe = new PipeState();

        /// <summary>One fixed sim step of recording (hook to Rider.OnStep).</summary>
        public void step(Rider r, bool tuck, bool grab = false)
        {
            t += Tuning.Step;
            if (!sampler.Step()) return;
            samples.Add(ReplaySample.of(r, tuck, t, grab));
            if (samples.Count <= MAX + 1200) return;
            samples.RemoveRange(0, 1200);
            faults.RemoveAll(f => f.t < start);
        }

        /// <summary>One landing of the ride recorded (hook to Rider.Landed); a clean one leaves no mark.</summary>
        public void Mark(Landing landing) { if (landing.Fault != LandingFault.None) faults.Add((t, landing)); }

        /// <summary>the last landing that went wrong within `span` s before the moment `at`, if any</summary>
        public Landing? FaultAt(double at, double span)
        {
            for (int i = faults.Count - 1; i >= 0; i--) if (faults[i].t <= at) return at - faults[i].t <= span ? faults[i].landing : (Landing?)null;
            return null;
        }

        public double start => samples.Count > 0 ? samples[0].t : 0;
        public double end => samples.Count > 0 ? samples[samples.Count - 1].t : 0;

        int index(double at)
        {
            int lo = 0, hi = samples.Count - 1;
            while (lo < hi) { int m = (lo + hi + 1) >> 1; if (samples[m].t <= at) lo = m; else hi = m - 1; }
            return lo;
        }

        /// <summary>The recorded state at time `at`, interpolated (headings take the short way round). The same object each call.</summary>
        public ReplaySample at(double at)
        {
            var s = samples;
            if (s.Count == 0) return null;
            int i = index(at);
            ReplaySample a = s[i], b = s[Math.Min(s.Count - 1, i + 1)];
            // a gap (a lift ride, a reset) is not interpolated across: hold the last sample
            double k = b.t > a.t && b.t - a.t < 0.5 ? Math.Max(0, Math.Min(1, (at - a.t) / (b.t - a.t))) : 0;
            double L(double u, double v) => u + (v - u) * k;
            double A(double u, double v) { double d = v - u; d = Math.Atan2(Math.Sin(d), Math.Cos(d)); return Math.Abs(d) < 1 ? u + d * k : (k < 0.5 ? u : v); }
            var c = cur;
            bool early = k < 0.5;
            c.t = at; c.x = L(a.x, b.x); c.y = L(a.y, b.y); c.z = L(a.z, b.z); c.h = A(a.h, b.h); c.hd = A(a.hd, b.hd);
            c.lg = L(a.lg, b.lg); c.e = L(a.e, b.e); c.vx = L(a.vx, b.vx); c.vy = L(a.vy, b.vy); c.vz = L(a.vz, b.vz);
            c.ln = L(a.ln, b.ln); c.fl = L(a.fl, b.fl); c.sq = L(a.sq, b.sq); c.jc = L(a.jc, b.jc); c.hc = L(a.hc, b.hc);
            c.ph = L(a.ph, b.ph);
            c.trick.Between(a.trick, b.trick, k);
            c.cf = early ? a.cf : b.cf; c.cs = early ? a.cs : b.cs; c.f = early ? a.f : b.f; c.on = early ? a.on : b.on;
            return c;
        }

        /// <summary>The latest sample at or before `at` with the rider on the snow, not crashed and not mid-air (rewind target).</summary>
        public ReplaySample goodGround(double at)
        {
            if (samples.Count == 0) return null;
            for (int i = index(at); i >= 0; i--) { var s = samples[i]; if ((s.f & 1) != 0 && (s.f & 4) == 0 && Math.Abs(s.fl) < 0.01) return s; }
            return null;
        }

        /// <summary>Drop everything after `at` (rewound: the run carries on from there).</summary>
        public void truncate(double at)
        {
            int i = index(at);
            if (samples.Count > i + 1) samples.RemoveRange(i + 1, samples.Count - i - 1);
            faults.RemoveAll(f => f.t > at);
            t = at; sampler.RestartOnNextStep();  // TS truncate refills the timer: the run resumes with a sample
        }

        /// <summary>Show a recorded state on the rider for this frame (`restore` puts the sim state back).</summary>
        public void overlay(Rider r, ReplaySample s, IGround pack)
        {
            if (!overlaid)
            {
                sx = r.X; sy = r.Y; sz = r.Z; svx = r.Vx; svy = r.Vy; svz = r.Vz; sHeading = r.Heading; sBoardYaw = r.BoardYaw; sOnGround = r.OnGround;
                sLateralG = r.LateralG; sEdge = r.Edge; sLean = r.Lean; sFlip = r.Flip; sSquat = r.Squat; sJumpCharge = r.JumpCharge; sCrashed = r.Crashed;
                sSpeed = r.Speed; sOnFoot = r.IsOnFoot; sTurnRate = r.TurnRate; sSwitch = r.Switch; sGoofy = r.Goofy;
                sHardCarve = r.HardCarve; sCrashFall = r.CrashFall; sCrashSide = r.CrashSide;
                Array.Copy(r.Normal, savedN, 3);
                savedTrick = TrickStash.Of(r); savedAcross = r.WeightAcross;
                savedPipe.Take(r.Pipe); savedSkate = r.Skate; savedLegs = r.Legs;
                overlaid = true;
            }
            r.X = s.x; r.Y = s.y; r.Z = s.z; r.Vx = s.vx; r.Vy = s.vy; r.Vz = s.vz; r.Heading = s.hd; r.BoardYaw = s.h;
            r.OnGround = (s.f & 1) != 0; r.LateralG = s.lg; r.EdgeAngle = s.e; r.Lean = s.ln; r.Flip = s.fl; r.Squat = s.sq; r.JumpCharge = s.jc; r.HardCarve = s.hc;
            r.Legs.Hips = s.ph;
            r.EdgeTarget = r.Edge; r.LeanTarget = r.Lean; r.TurnRate = 0; // BUG-056: the steer target and turn rate are not recorded
            r.Switch = (s.f & 8) != 0; r.Goofy = (s.f & 16) != 0; // FEAT-139
            r.WeightAcross = default; // nor is his weight on the edge
            r.Skate = SkateState.None; // nor is the skating: both feet are in
            r.Crashed = (s.f & 4) != 0 ? 0.5 : 0; r.CrashFall = s.cf; r.CrashSide = s.cs; // FEAT-148
            r.Speed = Geom2D.Length(s.vx, s.vy); r.IsOnFoot = s.on != 0;
            TrickStash.Plain(r);
            s.trick?.PutOn(r);
            pack.groundNormal(s.x, s.y, r.Normal);
            PipeRide.Replayed(r);
        }

        public void restore(Rider r)
        {
            if (!overlaid) return;
            r.X = sx; r.Y = sy; r.Z = sz; r.Vx = svx; r.Vy = svy; r.Vz = svz; r.Heading = sHeading; r.BoardYaw = sBoardYaw; r.OnGround = sOnGround;
            r.LateralG = sLateralG; r.Edge = sEdge; r.Lean = sLean; r.Flip = sFlip; r.Squat = sSquat; r.JumpCharge = sJumpCharge; r.Crashed = sCrashed;
            r.Speed = sSpeed; r.IsOnFoot = sOnFoot; r.TurnRate = sTurnRate; r.Switch = sSwitch; r.Goofy = sGoofy;
            r.HardCarve = sHardCarve; r.CrashFall = sCrashFall; r.CrashSide = sCrashSide;
            Array.Copy(savedN, r.Normal, 3);
            savedTrick.PutBack(r); savedTrick = default; r.WeightAcross = savedAcross;
            r.Pipe.Take(savedPipe); r.Skate = savedSkate; r.Legs = savedLegs;
            overlaid = false;
        }
    }
}
