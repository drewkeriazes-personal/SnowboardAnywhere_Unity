using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// One-step error against the FEAT-398 golden traces on the exact planes (fixtures/traces/*-plane.json, recorded by the
    /// TS repo's game/tools/trace_record.mjs): for every recorded 1/120 s step, load the TS state before it into the C#
    /// rider by field name, run one step with that frame's input, and compare every field with the TS state after it.
    /// Not the U-26 harness (no synth traces, no envelope test). crash-plane rides into a tree in the Collider (U-23);
    /// moguls-plane over the mogul field with an all-zero mask (U-22, MogulPlane).
    /// </summary>
    public class TraceStepTests
    {
        const double TOL = 1e-9;
        /// <summary>frame-level bookkeeping update() does around the steps, not part of one step</summary>
        static readonly HashSet<string> FRAME = new HashSet<string> { "accum", "end.0", "end.1", "end.2", "end.3", "stash.0", "stash.1", "stash.2", "stash.3", "stash.4", "alpha", "posed" };
        const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo runSteps = typeof(Rider).GetMethod("runSteps", ALL);
        static readonly FieldInfo accum = typeof(Rider).GetField("accum", ALL);

        internal static string FixturePath(string name, string dir = "traces")
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", dir, name + ".json");
                if (File.Exists(p)) return p;
            }
            throw new FileNotFoundException($"no fixtures/{dir} above the test directory", name);
        }

        /// <summary>one dotted trace field ("x", "surface.rock", "normal.2", "rng.s") as a getter and setter on a rider</summary>
        sealed class Slot
        {
            readonly FieldInfo[] path;
            readonly int index = -1;

            public Slot(string name)
            {
                var parts = name.Split('.');
                var list = new List<FieldInfo>();
                Type t = typeof(Rider);
                foreach (var p in parts)
                {
                    if (int.TryParse(p, out int i)) { index = i; break; }
                    var fi = t.GetField(p, ALL) ?? throw new MissingFieldException(t.Name, name);
                    list.Add(fi); t = fi.FieldType;
                }
                path = list.ToArray();
            }

            public Type Type => index >= 0 ? typeof(double) : path[path.Length - 1].FieldType;

            object Owner(Rider r)
            {
                object o = r;
                for (int i = 0; i < path.Length - (index >= 0 ? 0 : 1); i++) o = path[i].GetValue(o);
                return o;
            }

            public object Get(Rider r)
            {
                var o = Owner(r);
                return index >= 0 ? ((double[])o)[index] : path[path.Length - 1].GetValue(o);
            }

            public void Set(Rider r, object v)
            {
                var o = Owner(r);
                if (index >= 0) ((double[])o)[index] = (double)v;
                else path[path.Length - 1].SetValue(o, v);
            }
        }

        /// <summary>a trace value (JSON with non-finite numbers as strings) as the field's C# type</summary>
        static object Convert(object v, Type t)
        {
            if (t == typeof(double)) return v is string s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : (double)v;
            if (t == typeof(int)) return (int)(double)v;
            if (t == typeof(uint)) return (uint)(double)v;
            if (t.IsEnum) return Enum.Parse(t, (string)v);
            return v; // bool, string
        }

        static Input ToInput(Dictionary<string, object> o) => new Input
        {
            steer = (double)o["steer"], tuck = (bool)o["tuck"], brake = (bool)o["brake"], jumpHeld = (bool)o["jumpHeld"],
            jumpReleased = (bool)o["jumpReleased"], grab = (bool)o["grab"], squat = (bool)o["squat"], skate = (bool)o["skate"],
            lean = (double)o["lean"], balance = (double)o["balance"],
        };

        [TestCase("carve-plane")]
        [TestCase("brake-plane")]
        [TestCase("jump-plane")]
        [TestCase("crash-plane")]
        [TestCase("moguls-plane")]
        public void OneStepMatchesTs(string name)
        {
            var trace = (Dictionary<string, object>)Json.Parse(File.ReadAllText(FixturePath(name)));
            var ground = (Dictionary<string, object>)trace["ground"];
            bool moguls = (string)ground["kind"] == "mogulPlane";
            if (!moguls) Assert.That(ground["kind"], Is.EqualTo("plane"));
            Collider collider = null;
            if (ground.TryGetValue("cylinders", out var cyls)) // crash-plane's tree, kind 0 and no ground as the recorder adds it
            {
                collider = new Collider();
                foreach (List<object> c in (List<object>)cyls) collider.add((double)c[0], (double)c[1], (double)c[2], (double)c[3], (double)c[4]);
            }
            var rider = new Rider(moguls ? new MogulPlane((double)ground["deg"], (double)ground["amp"]) : new PlaneGround((double)ground["deg"]), collider);
            var names = (List<object>)trace["fields"];
            var slots = new Slot[names.Count];
            for (int i = 0; i < slots.Length; i++) slots[i] = new Slot((string)names[i]);

            var before = (List<object>)trace["initial"];
            double worst = 0; string worstAt = "none";
            int count = 0;
            foreach (Dictionary<string, object> frame in (List<object>)trace["frames"])
            {
                var steps = (List<object>)frame["steps"];
                for (int j = 0; j < steps.Count; j++)
                {
                    for (int i = 0; i < slots.Length; i++) slots[i].Set(rider, Convert(before[i], slots[i].Type));
                    var inp = ToInput((Dictionary<string, object>)frame["input"]);
                    if (j > 0) inp.jumpReleased = false; // the first step of the frame consumed the release edge
                    else { rider.lastHit = ""; rider.hitSpeed = 0; } // the recorder clears these before each frame
                    accum.SetValue(rider, Tuning.STEP);
                    runSteps.Invoke(rider, new object[] { inp });
                    var after = (List<object>)steps[j];
                    for (int i = 0; i < slots.Length; i++)
                    {
                        string field = (string)names[i];
                        if (FRAME.Contains(field)) continue;
                        object want = Convert(after[i], slots[i].Type), got = slots[i].Get(rider);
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
