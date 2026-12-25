using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// TraceNames covers every field of every golden trace and nothing else, and misses loudly, so a sim rename that
    /// forgets its entry fails here with the TS name rather than deep inside a trace replay.
    /// </summary>
    public class TraceNamesTests
    {
        /// <summary>the harness's by-name reads that are not trace fields themselves</summary>
        static readonly (Type Type, string TsName)[] HarnessReads =
        {
            // runSteps and accum: TraceStepTests; Rng.s: HashVectorTests and Audio.Tests' AudioParityTests
            (typeof(Rider), "runSteps"), (typeof(Rider), "accum"), (typeof(Rng), "s"),
        };

        [Test]
        public void EveryTraceFieldResolves()
        {
            var failures = new List<string>();
            WalkFixtures(failures, new HashSet<(Type, string)>());
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void EveryEntryIsUsed()
        {
            var used = new HashSet<(Type, string)>(HarnessReads);
            WalkFixtures(new List<string>(), used);
            var unused = TraceNames.Entries.Where(e => !used.Contains(e)).Select(e => $"{e.Type.Name}.{e.TsName}");
            Assert.That(unused, Is.Empty, "entries no trace field or harness read uses");
        }

        [Test]
        public void UnmappedNameThrowsNamingIt()
        {
            var e = Assert.Throws<KeyNotFoundException>(() => TraceNames.Field(typeof(Rider), "noSuchField"));
            StringAssert.Contains("'noSuchField'", e.Message);
            StringAssert.Contains(nameof(Rider), e.Message);
        }

        /// <summary>Rider has a `Pack` field, but the traces never hold it, so the map has no entry and must not find it</summary>
        [Test]
        public void NoFallbackToSameNamedMember()
        {
            Assert.That(typeof(Rider).GetField(nameof(Rider.Pack), TraceNames.Members), Is.Not.Null);
            Assert.Throws<KeyNotFoundException>(() => TraceNames.Field(typeof(Rider), nameof(Rider.Pack)));
        }

        /// <summary>resolves every field of every fixture in fixtures/traces/, collecting misses and each (type, TS name) used</summary>
        static void WalkFixtures(List<string> failures, HashSet<(Type, string)> used)
        {
            string dir = Path.GetDirectoryName(TraceStepTests.FixturePath(TraceStepTests.NAMES[0]));
            var files = Directory.GetFiles(dir, "*.json");
            Assert.That(files, Is.Not.Empty, dir);
            foreach (string file in files)
            {
                var trace = (Dictionary<string, object>)Json.Parse(File.ReadAllText(file));
                foreach (string field in (List<object>)trace["fields"])
                {
                    if (TraceNames.Retired.ContainsKey(field)) { used.Add((typeof(Rider), field)); continue; }
                    try
                    {
                        var path = TraceNames.Path(field, out _);
                        var segments = field.Split('.');
                        for (int i = 0; i < path.Length; i++) used.Add((path[i].ReflectedType, segments[i]));
                    }
                    catch (Exception e) when (e is KeyNotFoundException || e is MissingMemberException)
                    {
                        failures.Add($"{Path.GetFileName(file)} field '{field}': {e.Message}");
                    }
                }
            }
        }
    }
}
