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
    /// docs/developer-guide.md > Physics traces) as the C# tests read them: the fields as slots on a Rider, the inputs,
    /// and the trace's ground and collider built the way the recorder builds them.
    /// </summary>
    sealed class Trace
    {
        public const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public readonly string name;
        public readonly Dictionary<string, object> ground, start;
        public readonly string[] fields;
        public readonly Slot[] slots;
        public readonly List<object> initial;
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
            foreach (Dictionary<string, object> f in (List<object>)t["frames"]) frames.Add(f);
        }

        /// <summary>the trace's ground and collider: a plane, the mogul plane, or synth with every tree (Synth.World)</summary>
        public (IGround, Collider) World()
        {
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
                    return (new MogulPlane((double)ground["deg"], (double)ground["amp"]), null);
                case "pack":
                    Assert.That(ground["pack"], Is.EqualTo("synth"));
                    var w = Synth.World;
                    Assert.That(w.ground.pack.Meta.Build, Is.EqualTo(ground["build"]), "the trace's synth build (packs/synth or SBA_SYNTH_PACK)");
                    Assert.That(w.ground.mogulScale, Is.EqualTo(ground["mogulScale"]));
                    Assert.That(w.ground.mogulCreep, Is.EqualTo(ground["mogulCreep"]));
                    Assert.That(w.collider.cylinderCount, Is.EqualTo((int)(double)ground["cylinders"]), "trees in the collider");
                    return (w.ground, w.collider);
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
            steer = (double)o["steer"], tuck = (bool)o["tuck"], brake = (bool)o["brake"], jumpHeld = (bool)o["jumpHeld"],
            jumpReleased = (bool)o["jumpReleased"], grab = (bool)o["grab"], squat = (bool)o["squat"], skate = (bool)o["skate"],
            lean = (double)o["lean"], balance = (double)o["balance"],
        };

        /// <summary>a trace value (JSON with non-finite numbers as strings) as the field's C# type</summary>
        public static object Convert(object v, Type t)
        {
            if (t == typeof(double)) return v is string s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : (double)v;
            if (t == typeof(int)) return (int)(double)v;
            if (t == typeof(uint)) return (uint)(double)v;
            if (t.IsEnum) return Enum.Parse(t, (string)v);
            return v; // bool, string
        }

        /// <summary>one dotted trace field ("x", "surface.rock", "normal.2", "rng.s") as a getter and setter on a rider</summary>
        public sealed class Slot
        {
            readonly FieldInfo[] path;
            readonly int index = -1;

            public Slot(string name)
            {
                var list = new List<FieldInfo>();
                Type t = typeof(Rider);
                foreach (var p in name.Split('.'))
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
                        collider.add(d[i], d[i + 1], Math.Max(0.15, d[i + 3] * 0.02), d[i + 2] - 1.0, d[i + 2] + (double)d[i + 3]);
                }
                return world = new Loaded { ground = new DemGround(pack), collider = collider };
            }
        }
    }
}
