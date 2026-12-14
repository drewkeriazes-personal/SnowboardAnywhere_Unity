using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The 30 s envelope test (U-26): the C# rider rides each golden trace's case freely for 30 s from the trace's start
    /// with the recorder's inputs and frame lengths, and its path has to stay within an envelope of the TS path ridden the
    /// same way (fixtures/envelope/, 10 Hz samples printed by tools/trace_envelope.mjs from trace_record.mjs's cases; the
    /// generator checks its first 4 to 6 s against the golden trace step for step). See ENVELOPE for the bounds.
    /// </summary>
    public class TraceEnvelopeTests
    {
        static readonly double[] DTS = { 1.0 / 60, 1.0 / 72, 1.0 / 50, 1.0 / 60 };

        /// <summary>
        /// How far (m, 3D) the C# path may stray from the TS path (for the *-preset traces, from the C# sim's own recording) at any 10 Hz sample, by how chaotic the case is: how far
        /// a 1e-9 m/s error in the start velocity (the one-step tolerance) moves the C# path by 30 s, measured when this
        /// was written, then given room. Settling or smooth rides (braking to a stop, a carve or jump on a plane, the tree
        /// crashes, the straight synth run after the jump) move under 3e-8 m: 1e-6 m. Synth's rough snow amplifies it
        /// 150 to 850 times on the carve and the bumps (1.5e-7 and 8.5e-7 m): 1e-5 m. The mogul plane is chaotic, every
        /// bump hit feeding the next until the rider crashes (it moves 8 cm, and 3e-5 m from a 1e-12 kick): 0.1 m. A real
        /// port bug moves the rider metres.
        /// </summary>
        static readonly Dictionary<string, double> ENVELOPE = new Dictionary<string, double>
        {
            ["carve-plane"] = 1e-6, ["brake-plane"] = 1e-6, ["jump-plane"] = 1e-6, ["crash-plane"] = 1e-6, ["moguls-plane"] = 0.1,
            ["carve-synth"] = 1e-5, ["brake-synth"] = 1e-6, ["jump-synth"] = 1e-6, ["crash-synth"] = 1e-6, ["moguls-synth"] = 1e-5,
            ["moguls-plane-preset"] = 0.1, ["moguls-synth-preset"] = 1e-5, // as their TS twins
        };

        /// <summary>trace_record.mjs's CASES inputs at time t (s), given whether the previous frame held jump</summary>
        static Input CaseInput(string c, double t, bool prevJumpHeld)
        {
            var i = new Input();
            switch (c)
            {
                case "carve": i.Steer = t < 0.5 ? 0 : Math.Sin(Math.PI * (t - 0.5) / 1.2) > 0 ? 0.8 : -0.8; break;
                case "brake": i.Brake = t >= 1; break;
                case "jump": i.JumpHeld = t >= 0.5 && t < 1; i.JumpReleased = t >= 1 && prevJumpHeld; i.Steer = t >= 1 && t < 1.6 ? 1 : 0; break;
                case "moguls": i.Steer = 0.3 * Math.Sin(2 * Math.PI * t / 1.5); break;
                case "crash": break;
                default: throw new NotSupportedException(c);
            }
            return i;
        }

        /// <summary>the recorder's start: reset at the trace's start, then its speed along the snow</summary>
        internal static Rider Start(Trace trace, IGround ground, Collider collider)
        {
            var r = new Rider(ground, collider);
            double heading = (double)trace.start["heading"], v = (double)trace.start["v"];
            r.Reset((double)trace.start["x"], (double)trace.start["y"], heading, 1);
            if (!trace.synth && Case(trace.name) != "moguls") r.Surface.Groomed = 1;
            var n = ground.groundNormal(r.X, r.Y, new double[] { 0, 0, 1 });
            r.Vx = Math.Sin(heading) * v; r.Vy = Math.Cos(heading) * v;
            r.Vz = -(n[0] * r.Vx + n[1] * r.Vy) / n[2];
            return r;
        }

        /// <summary>the trace's case: "moguls" for moguls-plane and moguls-synth-preset</summary>
        internal static string Case(string name) => name.Substring(0, name.IndexOf('-'));

        /// <summary>
        /// the case ridden freely for `secs` with the recorder's inputs and frame lengths; `frame` sees each frame's number,
        /// length and input before the rider steps through it
        /// </summary>
        internal static void Ride(Rider r, string c, double secs, Action<int, double, Input> frame)
        {
            double t = 0;
            bool prevJumpHeld = false;
            for (int f = 0; t < secs; f++)
            {
                double dt = DTS[f % DTS.Length];
                var inp = CaseInput(c, t, prevJumpHeld);
                frame?.Invoke(f, dt, inp);
                prevJumpHeld = inp.JumpHeld;
                r.LastHit = ""; r.HitSpeed = 0; // as the recorder (RideFrame) does
                r.Update(dt, inp);
                t += dt;
            }
        }

        [TestCaseSource(typeof(TraceStepTests), nameof(TraceStepTests.NAMES))]
        public void StaysInTsEnvelope(string name)
        {
            var trace = new Trace(name);
            var (ground, collider) = trace.World();
            var tsPath = (Dictionary<string, object>)Json.Parse(File.ReadAllText(TraceStepTests.FixturePath(name, "envelope")));
            var cols = ((List<object>)tsPath["fields"]).ConvertAll(f => (string)f);
            var samples = (List<object>)tsPath["samples"];
            int every = (int)(double)tsPath["every"];
            double secs = (double)tsPath["secs"];

            var r = Start(trace, ground, collider);
            Assert.That(r.X, Is.EqualTo(Trace.Convert(trace.initial[Array.IndexOf(trace.fields, "x")], typeof(double))), "starts where the trace does");
            Assert.That(r.Vz, Is.EqualTo(Trace.Convert(trace.initial[Array.IndexOf(trace.fields, "vz")], typeof(double))), "starts as fast as the trace");

            var path = new List<double[]>();
            int k = 0;
            r.OnStep += () => { if (++k % every == 0) path.Add(new[] { k / 120.0, r.X, r.Y, r.Z }); };
            Ride(r, Case(name), secs, (f, dt, inp) =>
            {
                if (f >= trace.frames.Count) return; // the recorded frames: same inputs and frame lengths
                Assert.That(dt, Is.EqualTo((double)trace.frames[f]["dt"]), $"frame {f} dt");
                var want = Trace.ToInput((Dictionary<string, object>)trace.frames[f]["input"]);
                Assert.That(inp.Steer, Is.EqualTo(want.Steer).Within(1e-15), $"frame {f} steer"); // moguls' Math.Sin can differ in the last bit
                Assert.That(new[] { inp.Brake, inp.JumpHeld, inp.JumpReleased }, Is.EqualTo(new[] { want.Brake, want.JumpHeld, want.JumpReleased }), $"frame {f} input");
            });
            Assert.That(path.Count, Is.EqualTo(samples.Count), "samples");

            int ix = cols.IndexOf("x"), iy = cols.IndexOf("y"), iz = cols.IndexOf("z");
            double worst = 0, worstT = 0;
            for (int s = 0; s < samples.Count; s++)
            {
                var row = (List<object>)samples[s];
                double ex = path[s][1] - (double)row[ix], ey = path[s][2] - (double)row[iy], ez = path[s][3] - (double)row[iz];
                double d = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                if (d > worst || double.IsNaN(d)) { worst = double.IsNaN(d) ? double.PositiveInfinity : d; worstT = path[s][0]; }
                if (s % 50 == 49) TestContext.WriteLine($"  t {path[s][0],5:F1} s: off the TS path by {d:E2} m");
            }
            double bound = ENVELOPE[name];
            TestContext.WriteLine($"{name}: {secs} s, {r.Distance:F0} m ridden, worst {worst:E2} m off the TS path at {worstT:F1} s (envelope {bound:E0} m)");
            Assert.That(worst, Is.LessThanOrEqualTo(bound), $"off the TS path at {worstT:F1} s");
        }
    }
}
