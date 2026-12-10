using System;
using System.Collections.Generic;
using System.Reflection;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The TS names the golden traces and the trace harness use for sim members, mapped to the C# member each one reads.
    /// The traces are recorded by the TS game, so a C# rename of a traced member is one entry here and never a fixture
    /// edit. Strict: a TS name with no entry throws; there is no fallback to a same-named member. The values are strings,
    /// not nameof, because many of the members are private.
    /// </summary>
    static class TraceNames
    {
        public const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Dictionary<Type, Dictionary<string, string>> Map = new Dictionary<Type, Dictionary<string, string>>
        {
            [typeof(Rider)] = new Dictionary<string, string>
            {
                ["x"] = "x", ["y"] = "y", ["z"] = "z", ["vx"] = "vx", ["vy"] = "vy", ["vz"] = "vz", ["heading"] = "heading",
                ["switch"] = "switch", ["goofy"] = "goofy", ["onGround"] = "onGround", ["airTime"] = "airTime",
                ["jumpCharge"] = "jumpCharge", ["squat"] = "squat", ["speed"] = "speed", ["edge"] = "edge",
                ["edgeTarget"] = "edgeTarget", ["leanTarget"] = "leanTarget", ["turnRadius"] = "turnRadius", ["turnRate"] = "turnRate",
                ["carveAcc"] = "carveAcc", ["hardCarve"] = "hardCarve", ["carveShort"] = "carveShort", ["washout"] = "washout",
                ["crashSide"] = "crashSide", ["brakeMod"] = "brakeMod", ["brakePsi"] = "brakePsi", ["spin"] = "spin", ["flip"] = "flip",
                ["flipRate"] = "flipRate", ["tuckDir"] = "tuckDir", ["tuckT"] = "tuckT", ["tuckRate"] = "tuckRate", ["lean"] = "lean",
                ["pressMode"] = "pressMode", ["pressing"] = "pressing", ["pressBalance"] = "pressBalance", ["pressDir"] = "pressDir",
                ["pressT"] = "pressT", ["pressDist"] = "pressDist", ["pressFrom"] = "pressFrom", ["skate"] = "skate",
                ["skateT"] = "skateT", ["skatePhase"] = "skatePhase", ["crashed"] = "crashed", ["crashT"] = "crashT",
                ["crashMu"] = "crashMu", ["crashAir"] = "crashAir", ["crashFall"] = "crashFall", ["surface"] = "surface",
                ["snow"] = "snow", ["snowWorld"] = "snowWorld", ["chop"] = "chop", ["noseSink"] = "noseSink", ["normal"] = "normal",
                ["slopeDeg"] = "slopeDeg", ["skid"] = "skid", ["boardYaw"] = "boardYaw", ["brakeAmt"] = "brakeAmt",
                ["brakeSide"] = "brakeSide", ["brakeAcc"] = "brakeAcc", ["scrape"] = "scrape", ["slip"] = "slip", ["onFoot"] = "onFoot",
                ["strapState"] = "strapState", ["strapT"] = "strapT", ["stamina"] = "stamina", ["tired"] = "tired",
                ["sprinting"] = "sprinting", ["exertion"] = "exertion", ["sink"] = "sink", ["slideVx"] = "slideVx",
                ["slideVy"] = "slideVy", ["mantle"] = "mantle", ["crawling"] = "crawling", ["walkSlopeDeg"] = "walkSlopeDeg",
                ["slipT"] = "slipT", ["lateralG"] = "lateralG", ["landingShock"] = "landingShock", ["lastHit"] = "lastHit",
                ["rockOn"] = "rockOn", ["hitSpeed"] = "hitSpeed", ["boost"] = "boost", ["distance"] = "distance",
                ["maxSpeed"] = "maxSpeed", ["discipline"] = "discipline", ["fallLine"] = "fallLine", ["jumpMode"] = "jumpMode",
                ["catchRisk"] = "catchRisk", ["rng"] = "rng", ["steps"] = "steps", ["coarseSteps"] = "coarseSteps",
                ["squatUp"] = "squatUp", ["hardDrive"] = "hardDrive", ["chopT"] = "chopT", ["travelYaw"] = "travelYaw",
                ["brakeGamma"] = "brakeGamma", ["landTrick"] = "landTrick", ["landStep"] = "landStep", ["pressLock"] = "pressLock",
                ["pbDrift"] = "pbDrift", ["pbPushT"] = "pbPushT", ["pbPushLeft"] = "pbPushLeft", ["pbPushV"] = "pbPushV",
                ["pbNoise"] = "pbNoise", ["pbNoiseTo"] = "pbNoiseTo", ["pbNoiseT"] = "pbNoiseT", ["pbBump"] = "pbBump",
                ["pbVz"] = "pbVz", ["pbCorr"] = "pbCorr", ["walkVx"] = "walkVx", ["walkVy"] = "walkVy", ["hopHeld"] = "hopHeld",
                ["mantleFrom"] = "mantleFrom", ["mantleTo"] = "mantleTo", ["stepT"] = "stepT", ["accum"] = "accum",
                ["crashing"] = "crashing", ["prev"] = "prev", ["end"] = "end", ["stash"] = "stash", ["alpha"] = "alpha",
                ["posed"] = "posed", ["runSteps"] = "runSteps",
            },
            [typeof(SurfaceInfo)] = new Dictionary<string, string>
            {
                ["rock"] = "rock", ["scree"] = "scree", ["groomed"] = "groomed", ["canopy"] = "canopy", ["moguls"] = "moguls",
                ["shrub"] = "shrub", ["worn"] = "worn",
            },
            [typeof(SnowState)] = new Dictionary<string, string>
            {
                ["groomed"] = "groomed", ["powder"] = "powder", ["chop"] = "chop", ["ice"] = "ice", ["slush"] = "slush",
                ["rock"] = "rock", ["kind"] = "kind", ["depth"] = "depth", ["grip"] = "grip", ["drag0"] = "drag0", ["drag1"] = "drag1",
                ["turn"] = "turn", ["jolt"] = "jolt", ["skidScrub"] = "skidScrub",
            },
            [typeof(SnowWorld)] = new Dictionary<string, string>
            {
                ["hour"] = "hour", ["storm"] = "storm", ["newSnow"] = "newSnow", ["day"] = "day", ["zLow"] = "zLow",
                ["zHigh"] = "zHigh",
            },
            [typeof(Rng)] = new Dictionary<string, string> { ["s"] = "s" },
        };

        /// <summary>every (type, TS name) the map holds</summary>
        public static IEnumerable<(Type Type, string TsName)> Entries
        {
            get
            {
                foreach (var byType in Map)
                    foreach (var tsName in byType.Value.Keys) yield return (byType.Key, tsName);
            }
        }

        /// <summary>the C# member name for a TS name on a type; throws naming both when the map has no entry</summary>
        public static string CsName(Type type, string tsName)
        {
            if (Map.TryGetValue(type, out var names) && names.TryGetValue(tsName, out var csName)) return csName;
            throw new KeyNotFoundException($"TraceNames has no entry for TS name '{tsName}' on {type.Name}");
        }

        public static FieldInfo Field(Type type, string tsName)
        {
            string csName = CsName(type, tsName);
            return type.GetField(csName, Members) ?? throw Missing(type, tsName, csName, "field");
        }

        public static MethodInfo Method(Type type, string tsName)
        {
            string csName = CsName(type, tsName);
            return type.GetMethod(csName, Members) ?? throw Missing(type, tsName, csName, "method");
        }

        /// <summary>
        /// The fields a dotted trace field ("x", "surface.rock", "normal.2", "rng.s") walks from a Rider, and the array index
        /// a numeric segment names (-1 for none). A numeric segment ends the walk: the traces only index double arrays.
        /// </summary>
        public static FieldInfo[] Path(string dotted, out int index)
        {
            var path = new List<FieldInfo>();
            index = -1;
            Type type = typeof(Rider);
            foreach (var segment in dotted.Split('.'))
            {
                if (int.TryParse(segment, out int i)) { index = i; break; }
                var field = Field(type, segment);
                path.Add(field);
                type = field.FieldType;
            }
            return path.ToArray();
        }

        static MissingMemberException Missing(Type type, string tsName, string csName, string kind) =>
            new MissingMemberException($"TS name '{tsName}' maps to {type.Name}.{csName}, which is no {kind} of {type.Name}");
    }
}
