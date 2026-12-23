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
                ["x"] = "X", ["y"] = "Y", ["z"] = "Z", ["vx"] = "Vx", ["vy"] = "Vy", ["vz"] = "Vz", ["heading"] = "Heading",
                ["switch"] = "Switch", ["goofy"] = "Goofy", ["onGround"] = "OnGround", ["airTime"] = "AirTime",
                ["jumpCharge"] = "JumpCharge", ["squat"] = "Squat", ["speed"] = "Speed", ["edge"] = "Edge",
                ["edgeTarget"] = "EdgeTarget", ["leanTarget"] = "LeanTarget", ["turnRadius"] = "TurnRadius", ["turnRate"] = "TurnRate",
                ["carveAcc"] = "CarveAcc", ["hardCarve"] = "HardCarve", ["carveShort"] = "CarveShort", ["washout"] = "Washout",
                ["crashSide"] = "CrashSide", ["brakeMod"] = "BrakeMod", ["brakePsi"] = "BrakePsi", ["spin"] = "Spin", ["flip"] = "Flip",
                ["flipRate"] = "FlipRate", ["tuckDir"] = "TuckDir", ["tuckT"] = "TuckT", ["tuckRate"] = "TuckRate", ["lean"] = "Lean",
                ["pressMode"] = "PressMode", ["pressing"] = "Pressing", ["pressBalance"] = "PressBalance", ["pressDir"] = "PressDir",
                ["pressT"] = "PressT", ["pressDist"] = "PressDist", ["pressFrom"] = "PressFrom", ["skate"] = "Skate",
                ["skateT"] = "SkateT", ["skatePhase"] = "SkatePhase", ["crashed"] = "Crashed", ["crashT"] = "CrashT",
                ["crashMu"] = "CrashMu", ["crashAir"] = "CrashAir", ["crashFall"] = "CrashFall", ["surface"] = "Surface",
                ["snow"] = "Snow", ["snowWorld"] = "SnowWorld", ["chop"] = "Chop", ["noseSink"] = "NoseSink", ["normal"] = "Normal",
                ["slopeDeg"] = "SlopeDeg", ["skid"] = "Skid", ["boardYaw"] = "BoardYaw", ["brakeAmt"] = "BrakeAmt",
                ["brakeSide"] = "BrakeSide", ["brakeAcc"] = "BrakeAcc", ["scrape"] = "Scrape", ["slip"] = "Slip", ["onFoot"] = "IsOnFoot",
                ["strapState"] = "StrapState", ["strapT"] = "StrapT",
                ["sprinting"] = "Sprinting", ["exertion"] = "Exertion", ["sink"] = "Sink", ["slideVx"] = "SlideVx",
                ["slideVy"] = "SlideVy", ["mantle"] = "Mantle", ["crawling"] = "Crawling", ["walkSlopeDeg"] = "WalkSlopeDeg",
                ["slipT"] = "SlipT", ["lateralG"] = "LateralG", ["landingShock"] = "LandingShock", ["lastHit"] = "LastHit",
                ["rockOn"] = "RockOn", ["hitSpeed"] = "HitSpeed", ["boost"] = "Boost", ["distance"] = "Distance",
                ["maxSpeed"] = "MaxSpeed", ["discipline"] = "Discipline", ["fallLine"] = "FallLine", ["jumpMode"] = "JumpMode",
                ["catchRisk"] = "CatchRisk", ["rng"] = "Rng", ["steps"] = "Steps", ["coarseSteps"] = "CoarseSteps",
                ["squatUp"] = "SquatUp", ["hardDrive"] = "HardDrive", ["chopT"] = "ChopT", ["travelYaw"] = "TravelYaw",
                ["brakeGamma"] = "BrakeGamma", ["landTrick"] = "LandTrick", ["landStep"] = "LandStep", ["pressLock"] = "PressLock",
                ["pbDrift"] = "PbDrift", ["pbPushT"] = "PbPushT", ["pbPushLeft"] = "PbPushLeft", ["pbPushV"] = "PbPushV",
                ["pbNoise"] = "PbNoise", ["pbNoiseTo"] = "PbNoiseTo", ["pbNoiseT"] = "PbNoiseT", ["pbBump"] = "PbBump",
                ["pbVz"] = "PbVz", ["pbCorr"] = "PbCorr", ["walkVx"] = "WalkVx", ["walkVy"] = "WalkVy", ["hopHeld"] = "HopHeld",
                ["mantleFrom"] = "MantleFrom", ["mantleTo"] = "MantleTo", ["stepT"] = "StepT", ["accum"] = "_accum",
                ["crashing"] = "_crashing", ["prev"] = "_prev", ["end"] = "_end", ["stash"] = "_stash", ["alpha"] = "_alpha",
                ["posed"] = "_posed", ["runSteps"] = "RunSteps",
            },
            [typeof(SurfaceInfo)] = new Dictionary<string, string>
            {
                ["rock"] = "Rock", ["scree"] = "Scree", ["groomed"] = "Groomed", ["canopy"] = "Canopy", ["moguls"] = "Moguls",
                ["shrub"] = "Shrub", ["worn"] = "Worn",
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

        /// <summary>
        /// TS rider fields the C# sim dropped on purpose, each with the one value a trace may hold: at it TS rides as the C#
        /// rider does. A trace where one moves fails its replay (Trace.Slot), so the column is still checked.
        /// </summary>
        public static readonly Dictionary<string, object> Retired = new Dictionary<string, object>
        {
            ["stamina"] = 4.0, ["tired"] = false, // the sprint on foot has no limit; here TS's is full
        };

        /// <summary>every (type, TS name) the map and <see cref="Retired"/> hold</summary>
        public static IEnumerable<(Type Type, string TsName)> Entries
        {
            get
            {
                foreach (var byType in Map)
                    foreach (var tsName in byType.Value.Keys) yield return (byType.Key, tsName);
                foreach (var tsName in Retired.Keys) yield return (typeof(Rider), tsName);
            }
        }

        /// <summary>the C# member name for a TS name on a type; throws naming both when the map has no entry</summary>
        static string CsName(Type type, string tsName)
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
