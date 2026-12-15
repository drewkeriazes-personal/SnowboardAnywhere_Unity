using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Records the *-preset traces: a TS mogul trace's case ridden by the C# sim on <see cref="MogulShape.Default"/>, the
    /// field the game rides, which TS cannot record because it has no shape knobs. It also re-records a TS trace in place
    /// on TS's field where the Unity sim leaves TS on purpose (the air spin's wind-up): the same start, case and lengths. The step trace (fixtures/traces/) and the
    /// 30 s path (fixtures/envelope/) come from one free ride, as TraceEnvelopeTests rides it, so TraceStepTests and
    /// TraceEnvelopeTests check them unchanged. They lock the default field's ride against regressions; they prove nothing
    /// about TS fidelity, which the TS traces they copy their start and inputs from still do on TS's field. Explicit: run it
    /// by hand after a change that moves the default field's ride on purpose, and say so in the PR.
    /// </summary>
    [Explicit("writes fixtures; run by hand to re-record")]
    public class TraceRecordTests
    {
        const string Source = "Unity sim (dotnet TraceRecordTests) on Sim.MogulShape.Default: a regression lock, not TS fidelity; "
            + "start, case and frame lengths from the TS trace of the same name without -preset";
        const double Secs = 30;
        const int Every = 12;
        static readonly string[] PathFields = { "t", "x", "y", "z", "speed", "heading", "onGround", "crashed" };

        const string InPlace = "Unity sim (dotnet TraceRecordTests) on TS's field: the TS trace's start, case and frame lengths "
            + "ridden by the C# sim, where its air spin takes a wind-up and TS's does not; a regression lock, not TS fidelity";

        [TestCase("moguls-plane", true)]
        [TestCase("moguls-synth", true)]
        [TestCase("jump-plane", false)]
        [TestCase("jump-synth", false)]
        [TestCase("moguls-plane", false)]
        [TestCase("moguls-synth", false)]
        public void RecordPresetTrace(string tsName, bool preset)
        {
            var ts = new Trace(tsName);
            var tsJson = (Dictionary<string, object>)Pack.Json.Parse(File.ReadAllText(TraceStepTests.FixturePath(tsName)));
            Assert.That(tsJson.ContainsKey("mogulShape"), Is.False, "record from a TS trace");
            string name = preset ? tsName + "-preset" : tsName;
            var (ground, collider) = ts.World();
            if (preset) Moguls.Shape = MogulShape.Default; // after World(), which puts the TS trace on TS's field
            var r = TraceEnvelopeTests.Start(ts, ground, collider);

            var initial = State(ts, r);
            var frames = new List<(double dt, Input input, List<object[]> steps)>();
            List<object[]> steps = null; // the frame being recorded; none past the TS trace's length
            var path = new List<object[]>();
            int k = 0;
            r.OnStep += () =>
            {
                steps?.Add(State(ts, r));
                if (++k % Every == 0) path.Add(new object[] { k / 120.0, r.X, r.Y, r.Z, r.Speed, r.Heading, r.OnGround, r.Crashed });
            };
            TraceEnvelopeTests.Ride(r, TraceEnvelopeTests.Case(tsName), Secs, (f, dt, inp) =>
            {
                steps = f < ts.frames.Count ? new List<object[]>() : null;
                // a copy: the ride may reuse one Input across frames
                var copy = new Input
                {
                    Steer = inp.Steer, Tuck = inp.Tuck, Brake = inp.Brake, JumpHeld = inp.JumpHeld, JumpReleased = inp.JumpReleased,
                    Grab = inp.Grab, Squat = inp.Squat, Skate = inp.Skate, Lean = inp.Lean, Balance = inp.Balance,
                };
                if (steps != null) frames.Add((dt, copy, steps));
            });

            Write(TraceStepTests.FixturePath(tsName).Replace(tsName + ".json", name + ".json"), w =>
            {
                w.WriteNumber("format", 1);
                w.WriteString("name", name);
                w.WriteString("source", preset ? Source : InPlace);
                if (preset) w.WriteString("mogulShape", MogulShape.Default.ToString());
                foreach (var key in new[] { "seed", "step", "ground", "start", "fields" })
                {
                    w.WritePropertyName(key);
                    Value(w, tsJson[key]);
                }
                w.WritePropertyName("initial");
                Value(w, initial);
                w.WriteStartArray("frames");
                foreach (var (dt, input, frameSteps) in frames)
                {
                    w.WriteStartObject();
                    w.WriteNumber("dt", dt);
                    w.WriteStartObject("input");
                    w.WriteNumber("steer", input.Steer); w.WriteBoolean("tuck", input.Tuck); w.WriteBoolean("brake", input.Brake);
                    w.WriteBoolean("jumpHeld", input.JumpHeld); w.WriteBoolean("jumpReleased", input.JumpReleased);
                    w.WriteBoolean("grab", input.Grab); w.WriteBoolean("squat", input.Squat); w.WriteBoolean("skate", input.Skate);
                    w.WriteNumber("lean", input.Lean); w.WriteNumber("balance", input.Balance);
                    w.WriteEndObject();
                    w.WritePropertyName("steps");
                    Value(w, frameSteps);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
            Write(TraceStepTests.FixturePath(tsName, "envelope").Replace(tsName + ".json", name + ".json"), w =>
            {
                w.WriteNumber("format", 1);
                w.WriteString("name", name);
                w.WriteString("source", preset ? Source : InPlace);
                w.WriteNumber("secs", Secs);
                w.WriteNumber("every", Every);
                w.WritePropertyName("fields");
                Value(w, PathFields);
                w.WritePropertyName("samples");
                Value(w, path);
            });
            TestContext.WriteLine($"{name}: {frames.Count} frames, {k} steps in {Secs} s, {path.Count} path samples");
        }

        /// <summary>the rider's state in the trace's field order, as the TS recorder writes it</summary>
        static object[] State(Trace t, Rider r) => Array.ConvertAll(t.slots, s => s.Get(r));

        static void Write(string path, Action<Utf8JsonWriter> body)
        {
            using var file = File.Create(path);
            using var w = new Utf8JsonWriter(file);
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }

        /// <summary>a value as the TS recorder writes it: non-finite numbers as strings, enums by their TS name</summary>
        static void Value(Utf8JsonWriter w, object v)
        {
            switch (v)
            {
                case null: w.WriteNullValue(); break;
                case double d when double.IsFinite(d): w.WriteNumberValue(d); break;
                case double d: w.WriteStringValue(double.IsNaN(d) ? "NaN" : d > 0 ? "Infinity" : "-Infinity"); break;
                case int i: w.WriteNumberValue(i); break;
                case uint u: w.WriteNumberValue(u); break;
                case bool b: w.WriteBooleanValue(b); break;
                case string s: w.WriteStringValue(s); break;
                case Enum e: var n = e.ToString(); w.WriteStringValue(char.ToLowerInvariant(n[0]) + n.Substring(1)); break;
                case Dictionary<string, object> o:
                    w.WriteStartObject();
                    foreach (var kv in o) { w.WritePropertyName(kv.Key); Value(w, kv.Value); }
                    w.WriteEndObject();
                    break;
                case System.Collections.IEnumerable list:
                    w.WriteStartArray();
                    foreach (var x in list) Value(w, x);
                    w.WriteEndArray();
                    break;
                default: throw new NotSupportedException($"trace value {v.GetType()}");
            }
        }
    }
}
