using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The FEAT-398 golden traces (fixtures/traces/, recorded by the TS repo's game/tools/trace_record.mjs; the format is in
    /// docs/dev/testing.md > Physics traces) as the C# tests read them: the fields as slots on a Rider, the inputs,
    /// and the trace's ground and collider built the way the recorder builds them. A trace with a `mogulShape` was recorded
    /// from the C# sim on that shape (TraceRecordTests); a TS trace has none and rides TS's own field.
    /// </summary>
    sealed class Trace
    {
        public readonly string name;
        public readonly Dictionary<string, object> ground, start;
        public readonly string[] fields;
        public readonly Slot[] slots;
        public readonly List<object> initial;
        /// <summary>the mogul field it was recorded on: TS's, or the C# shape the trace names</summary>
        public readonly MogulShape shape;
        public readonly List<Dictionary<string, object>> frames = new List<Dictionary<string, object>>();
        public bool synth => (string)ground["kind"] == "pack";

        public Trace(string name)
        {
            this.name = name;
            var t = (Dictionary<string, object>)Json.Parse(File.ReadAllText(TraceStepTests.FixturePath(name)));
            Assert.That(t["format"], Is.EqualTo(1.0), "trace format");
            ground = (Dictionary<string, object>)t["ground"];
            start = (Dictionary<string, object>)t["start"];
            var names = (List<object>)t["fields"];
            fields = names.ConvertAll(n => (string)n).ToArray();
            slots = Array.ConvertAll(fields, f => new Slot(f));
            initial = (List<object>)t["initial"];
            shape = t.TryGetValue("mogulShape", out var k) ? MogulShape.Parse((string)k) : MogulShape.Ported;
            foreach (Dictionary<string, object> f in (List<object>)t["frames"]) frames.Add(f);
        }

        /// <summary>
        /// the trace's ground and collider: a plane, the mogul plane, or synth with every tree (Synth.World), its mogul field
        /// of the trace's shape, or of <paramref name="mogulShape"/> when given
        /// </summary>
        public (IGround, Collider) World(MogulShape mogulShape = null)
        {
            var field = mogulShape ?? shape;
            switch ((string)ground["kind"])
            {
                case "plane":
                    Collider collider = null;
                    if (ground.TryGetValue("cylinders", out var cyls)) // crash-plane's tree, kind 0 and no ground as the recorder adds it
                    {
                        collider = new Collider();
                        foreach (List<object> c in (List<object>)cyls) collider.add((double)c[0], (double)c[1], (double)c[2], (double)c[3], (double)c[4]);
                    }
                    return (new PlaneGround((double)ground["deg"]), collider);
                case "mogulPlane":
                    return (new MogulPlane((double)ground["deg"], (double)ground["amp"], field), null);
                case "pack":
                    Assert.That(ground["pack"], Is.EqualTo("synth"));
                    var w = Synth.World;
                    var g = new DemGround(w.ground.pack, true, field); // its own, so no trace's shape reaches another test
                    Assert.That(g.pack.Meta.Build, Is.EqualTo(ground["build"]), "the trace's synth build (packs/synth or SBA_SYNTH_PACK)");
                    Assert.That(g.mogulScale, Is.EqualTo(ground["mogulScale"]));
                    Assert.That(g.mogulCreep, Is.EqualTo(ground["mogulCreep"]));
                    Assert.That(w.collider.cylinderCount, Is.EqualTo((int)(double)ground["cylinders"]), "trees in the collider");
                    return (g, w.collider);
                default:
                    throw new NotSupportedException($"{name}: ground {ground["kind"]}");
            }
        }

        /// <summary>a rider on the trace's ground with the given state (an array in `fields` order)</summary>
        public void Load(Rider r, List<object> state)
        {
            for (int i = 0; i < slots.Length; i++) slots[i].Set(r, Convert(state[i], slots[i].Type));
        }

        public static Input ToInput(Dictionary<string, object> o) => new Input
        {
            Steer = (double)o["steer"], Tuck = (bool)o["tuck"], Brake = (bool)o["brake"], JumpHeld = (bool)o["jumpHeld"],
            JumpReleased = (bool)o["jumpReleased"], Grab = (bool)o["grab"], Squat = (bool)o["squat"], Skate = (bool)o["skate"],
            Lean = (double)o["lean"], Balance = (double)o["balance"],
        };

        /// <summary>a trace value (JSON with non-finite numbers as strings) as the field's C# type</summary>
        public static object Convert(object v, Type t)
        {
            if (t == typeof(double)) return v is string s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : (double)v;
            if (t == typeof(int)) return (int)(double)v;
            if (t == typeof(uint)) return (uint)(double)v;
            if (t.IsEnum) return Enum.Parse(t, (string)v, true); // the TS text is the C# name with a lowercase first letter
            return v; // bool, string
        }

        /// <summary>
        /// one dotted trace field ("x", "surface.rock", "normal.2", "rng.s") as a getter and setter on a rider; a
        /// TraceNames.Retired one reads its one value and sets nothing
        /// </summary>
        public sealed class Slot
        {
            readonly FieldInfo[] path;
            readonly int index;
            readonly object retired;

            public Slot(string name)
            {
                if (!TraceNames.Retired.TryGetValue(name, out retired)) path = TraceNames.Path(name, out index);
            }

            public Type Type => retired != null ? retired.GetType() : index >= 0 ? typeof(double) : path[path.Length - 1].FieldType;

            object Owner(Rider r)
            {
                object o = r;
                for (int i = 0; i < path.Length - (index >= 0 ? 0 : 1); i++) o = path[i].GetValue(o);
                return o;
            }

            public object Get(Rider r)
            {
                if (retired != null) return retired;
                var o = Owner(r);
                return index >= 0 ? ((double[])o)[index] : path[path.Length - 1].GetValue(o);
            }

            public void Set(Rider r, object v)
            {
                if (retired != null) return;
                var o = Owner(r);
                if (index >= 0) ((double[])o)[index] = (double)v;
                else path[path.Length - 1].SetValue(o, v);
            }
        }
    }

    /// <summary>
    /// The synthetic mountain as trace_record.mjs rides it: every height and mask tile loaded, the baked tree lines, and a
    /// collider holding every tree of every tree cell the way TS Vegetation adds them (radius max(0.15, 0.02 h), from z - 1
    /// to z + h, kind 0, no ground) and nothing else, never changed while riding. Loaded once per test run. Needs
    /// packs/synth (or SBA_SYNTH_PACK); without it the tests that use it are ignored.
    /// </summary>
    static class Synth
    {
        public sealed class Loaded { public DemGround ground; public Collider collider; }

        static Loaded world;

        internal static string Dir()
        {
            string dir = Environment.GetEnvironmentVariable("SBA_SYNTH_PACK");
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir == null && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) dir = Path.Combine(d.FullName, "packs", "synth");
            if (dir == null || !File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir} (or set SBA_SYNTH_PACK)");
            return dir;
        }

        public static Loaded World
        {
            get
            {
                if (world != null) return world;
                var pack = PackReader.Load(Dir());
                pack.LoadAllTiles();
                var collider = new Collider();
                foreach (var cell in pack.Meta.Instances.TreeCells)
                {
                    var d = pack.ReadRecords("trees", cell);
                    for (int i = 0; i < d.Length; i += PackReader.RecordFloats)
                        collider.add(d[i], d[i + 1], Math.Max(0.15, d[i + 3] * 0.02), d[i + 2] - 1.0, d[i + 2] + (double)d[i + 3],
                            tapers: true);
                }
                pack.Canopy?.Load(); // as RideSession loads it: the stand the snow reads, which the traces' snow-free days leave unchanged
                return world = new Loaded { ground = new DemGround(pack), collider = collider };
            }
        }
    }
}
