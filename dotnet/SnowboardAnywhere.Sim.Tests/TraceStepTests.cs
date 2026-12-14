using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// One-step error against the FEAT-398 golden traces (fixtures/traces/: five cases on an exact plane and on synth, and
    /// the two mogul cases on the default shape recorded from the C# sim, TraceRecordTests): for every recorded 1/120 s step, load the TS state before it into the C# rider through TraceNames, run one step
    /// with that frame's input, and compare every field with the TS state after it. Planes are the exact plane, the mogul
    /// plane (MogulPlane) and crash-plane's one tree; synth is DemGround with every tree in the Collider (Synth.World).
    /// The free-running 30 s rides are TraceEnvelopeTests.
    /// </summary>
    public class TraceStepTests
    {
        const double TOL = 1e-9;
        /// <summary>frame-level bookkeeping update() does around the steps, not part of one step</summary>
        static readonly HashSet<string> FRAME = new HashSet<string> { "accum", "end.0", "end.1", "end.2", "end.3", "stash.0", "stash.1", "stash.2", "stash.3", "stash.4", "alpha", "posed" };
        static readonly MethodInfo runSteps = TraceNames.Method(typeof(Rider), "runSteps");
        static readonly FieldInfo accum = TraceNames.Field(typeof(Rider), "accum");

        internal static string FixturePath(string name, string dir = "traces")
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", dir, name + ".json");
                if (File.Exists(p)) return p;
            }
            throw new FileNotFoundException($"no fixtures/{dir} above the test directory", name);
        }

        public static readonly string[] NAMES =
        {
            "carve-plane", "brake-plane", "jump-plane", "crash-plane", "moguls-plane",
            "carve-synth", "brake-synth", "jump-synth", "crash-synth", "moguls-synth",
            "moguls-plane-preset", "moguls-synth-preset", // the C# sim on the default mogul shape (TraceRecordTests)
        };

        [TestCaseSource(nameof(NAMES))]
        public void OneStepMatchesTs(string name)
        {
            var trace = new Trace(name);
            var (ground, collider) = trace.World();
            var rider = new Rider(ground, collider);
            var before = trace.initial;
            double worst = 0; string worstAt = "none";
            int count = 0;
            foreach (var frame in trace.frames)
            {
                var steps = (List<object>)frame["steps"];
                for (int j = 0; j < steps.Count; j++)
                {
                    trace.Load(rider, before);
                    var inp = Trace.ToInput((Dictionary<string, object>)frame["input"]);
                    if (j > 0) inp.JumpReleased = false; // the first step of the frame consumed the release edge
                    else { rider.LastHit = ""; rider.HitSpeed = 0; } // the recorder clears these before each frame
                    accum.SetValue(rider, Tuning.Step);
                    runSteps.Invoke(rider, new object[] { inp });
                    var after = (List<object>)steps[j];
                    for (int i = 0; i < trace.slots.Length; i++)
                    {
                        string field = trace.fields[i];
                        if (FRAME.Contains(field)) continue;
                        object want = Trace.Convert(after[i], trace.slots[i].Type), got = trace.slots[i].Get(rider);
                        if (want is double w)
                        {
                            double g = (double)got;
                            double err = w.Equals(g) ? 0 : Math.Abs(g - w) / Math.Max(1, Math.Abs(w));
                            if (double.IsNaN(err)) err = double.PositiveInfinity;
                            if (err > worst) { worst = err; worstAt = $"{field} at step {count} (C# {g:R}, TS {w:R})"; }
                        }
                        else Assert.That(got, Is.EqualTo(want), $"{field} at step {count}");
                    }
                    before = after;
                    count++;
                }
            }
            TestContext.WriteLine($"{name}: {count} steps, worst one-step error {worst:E2} ({worstAt})");
            Assert.That(worst, Is.LessThan(TOL), worstAt);
        }
    }
}
