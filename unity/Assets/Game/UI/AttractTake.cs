using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-454 (U-71): an `AttractTake` v1 (TS world/AttractGhosts.ts): a recorded ride the menu replays as a ghost.
    /// Only what the stand-in figure draws is read from each sample (TS sim/Replay.ts ReplaySample): t, x, y, z (pack
    /// metres), h (board yaw), hd (heading), e (edge angle), f (flags: 1 on the ground, 4 crashed). U-28 ports the full loader.
    /// </summary>
    public sealed class AttractTake
    {
        public struct Sample { public double t, x, y, z, h, hd, e; public int f; }

        public string discipline = "board", stance = "regular", outfit = "";
        /// <summary>times from 0</summary>
        public Sample[] samples;
        /// <summary>FEAT-181: seconds after the menu goes live before it first sets off, and how often after (at least its length)</summary>
        public double delay, every;
        public double end => samples[samples.Length - 1].t;

        /// <summary>null for a take of another version or with fewer than two samples</summary>
        public static AttractTake Read(string json)
        {
            var o = (Dictionary<string, object>)Json.Parse(json);
            if (AttractContent.Num(o, "version", 0) != 1 || !(o.TryGetValue("samples", out var so) && so is List<object> list) || list.Count < 2) return null;
            var t = new AttractTake { samples = new Sample[list.Count] };
            if (o.TryGetValue("discipline", out var d) && d is string ds) t.discipline = ds;
            if (o.TryGetValue("stance", out var st) && st is string sts) t.stance = sts;
            if (o.TryGetValue("outfit", out var of) && of is string ofs) t.outfit = ofs;
            double t0 = AttractContent.Num((Dictionary<string, object>)list[0], "t", 0);
            for (int i = 0; i < list.Count; i++)
            {
                var s = (Dictionary<string, object>)list[i];
                double N(string k) => AttractContent.Num(s, k, 0);
                t.samples[i] = new Sample { t = N("t") - t0, x = N("x"), y = N("y"), z = N("z"), h = N("h"), hd = N("hd"), e = N("e"), f = (int)N("f") };
            }
            t.delay = Math.Max(0, AttractContent.Num(o, "delay", 0));
            t.every = Math.Max(t.end, AttractContent.Num(o, "every", 0));
            return t;
        }

        /// <summary>
        /// The take at time t, interpolated as TS Replay.at: headings the short way round (a jump over 1 rad snaps at the
        /// half), and a gap of 0.5 s or more (a lift ride, a reset) held, not interpolated across.
        /// </summary>
        public Sample At(double t)
        {
            int lo = 0, hi = samples.Length - 1;
            while (lo < hi) { int m = (lo + hi + 1) >> 1; if (samples[m].t <= t) lo = m; else hi = m - 1; }
            Sample a = samples[lo], b = samples[Math.Min(samples.Length - 1, lo + 1)];
            double k = b.t > a.t && b.t - a.t < 0.5 ? Math.Max(0, Math.Min(1, (t - a.t) / (b.t - a.t))) : 0;
            double L(double u, double v) => u + (v - u) * k;
            double A(double u, double v) { double dd = Math.Atan2(Math.Sin(v - u), Math.Cos(v - u)); return Math.Abs(dd) < 1 ? u + dd * k : k < 0.5 ? u : v; }
            return new Sample { t = t, x = L(a.x, b.x), y = L(a.y, b.y), z = L(a.z, b.z), h = A(a.h, b.h), hd = A(a.hd, b.hd), e = L(a.e, b.e), f = k < 0.5 ? a.f : b.f };
        }
    }
}
