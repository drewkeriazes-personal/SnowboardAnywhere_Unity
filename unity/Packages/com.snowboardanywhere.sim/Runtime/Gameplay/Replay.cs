using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>A replay frame: the ghost fields plus what the pose needs (heading, velocity, lean, flip, squat, jump charge, on foot, hard carve, crash fall and side).</summary>
    public sealed class ReplaySample : GhostSample
    {
        public double hd, vx, vy, vz, ln, fl, sq, jc, on, hc, cf, cs;
    }

    /// <summary>
    /// FEAT-043: the session recording behind the replay viewer and the practice rewind (sim/Replay.ts). The rider is
    /// sampled at 20 Hz in the ghost format plus the pose fields; the last 20 minutes are kept. The 20 Hz timer keeps
    /// TS's frame-rate quirk (it drops the remainder), as only the time trial's was ruled on (BUG-187).
    /// </summary>
    public sealed class Replay
    {
        const double DT = 0.05;
        const int MAX = 24000;

        public readonly List<ReplaySample> samples = new List<ReplaySample>();
        /// <summary>session time recorded so far (s)</summary>
        public double t;
        double acc = DT;
        readonly ReplaySample cur = new ReplaySample();

        // the rider fields a frame drives, saved and put back around a replay or rewind frame (TS FIELDS)
        bool overlaid;
        double sx, sy, sz, svx, svy, svz, sHeading, sBoardYaw, sLateralG, sEdge, sLean, sFlip, sSquat, sJumpCharge, sCrashed, sSpeed, sTurnRate, sPressBalance, sHardCarve, sCrashFall, sCrashSide;
        bool sOnGround, sOnFoot, sSwitch, sGoofy, sPressing;
        readonly double[] savedN = new double[3];

        public void record(double dt, Rider r, bool tuck)
        {
            t += dt; acc += dt;
            if (acc < DT) return;
            acc = 0;
            samples.Add(new ReplaySample
            {
                t = t, x = r.x, y = r.y, z = r.z, h = r.boardYaw, lg = r.lateralG, e = r.edgeAngle, f = GhostSample.flags(r, tuck),
                hd = r.heading, vx = r.vx, vy = r.vy, vz = r.vz, ln = r.lean, fl = r.flip, sq = r.squat, jc = r.jumpCharge, on = r.onFoot ? 1 : 0, hc = r.hardCarve, cf = r.crashFall, cs = r.crashSide,
            });
            if (samples.Count > MAX + 1200) samples.RemoveRange(0, 1200);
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
            t = at; acc = DT;
        }

        /// <summary>Show a recorded state on the rider for this frame (`restore` puts the sim state back).</summary>
        public void overlay(Rider r, ReplaySample s, IGround pack)
        {
            if (!overlaid)
            {
                sx = r.x; sy = r.y; sz = r.z; svx = r.vx; svy = r.vy; svz = r.vz; sHeading = r.heading; sBoardYaw = r.boardYaw; sOnGround = r.onGround;
                sLateralG = r.lateralG; sEdge = r.edge; sLean = r.lean; sFlip = r.flip; sSquat = r.squat; sJumpCharge = r.jumpCharge; sCrashed = r.crashed;
                sSpeed = r.speed; sOnFoot = r.onFoot; sTurnRate = r.turnRate; sSwitch = r.@switch; sGoofy = r.goofy; sPressBalance = r.pressBalance;
                sPressing = r.pressing; sHardCarve = r.hardCarve; sCrashFall = r.crashFall; sCrashSide = r.crashSide;
                Array.Copy(r.normal, savedN, 3);
                overlaid = true;
            }
            r.x = s.x; r.y = s.y; r.z = s.z; r.vx = s.vx; r.vy = s.vy; r.vz = s.vz; r.heading = s.hd; r.boardYaw = s.h;
            r.onGround = (s.f & 1) != 0; r.lateralG = s.lg; r.edgeAngle = s.e; r.lean = s.ln; r.flip = s.fl; r.squat = s.sq; r.jumpCharge = s.jc; r.hardCarve = s.hc;
            r.edgeTarget = r.edge; r.leanTarget = r.lean; r.turnRate = 0; // BUG-056: the steer target and turn rate are not recorded
            r.@switch = (s.f & 8) != 0; r.goofy = (s.f & 16) != 0; // FEAT-139
            r.pressBalance = 0; r.pressing = false; // FEAT-140: the balance is not recorded
            r.crashed = (s.f & 4) != 0 ? 0.5 : 0; r.crashFall = s.cf; r.crashSide = s.cs; // FEAT-148
            r.speed = DetMath.hypot(s.vx, s.vy); r.onFoot = s.on != 0;
            pack.groundNormal(s.x, s.y, r.normal);
        }

        public void restore(Rider r)
        {
            if (!overlaid) return;
            r.x = sx; r.y = sy; r.z = sz; r.vx = svx; r.vy = svy; r.vz = svz; r.heading = sHeading; r.boardYaw = sBoardYaw; r.onGround = sOnGround;
            r.lateralG = sLateralG; r.edge = sEdge; r.lean = sLean; r.flip = sFlip; r.squat = sSquat; r.jumpCharge = sJumpCharge; r.crashed = sCrashed;
            r.speed = sSpeed; r.onFoot = sOnFoot; r.turnRate = sTurnRate; r.@switch = sSwitch; r.goofy = sGoofy; r.pressBalance = sPressBalance;
            r.pressing = sPressing; r.hardCarve = sHardCarve; r.crashFall = sCrashFall; r.crashSide = sCrashSide;
            Array.Copy(savedN, r.normal, 3);
            overlaid = false;
        }
    }
}
