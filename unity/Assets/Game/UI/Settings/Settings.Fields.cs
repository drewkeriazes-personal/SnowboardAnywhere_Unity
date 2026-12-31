using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// TS defaultSettings, in its DEFAULTS' field order, which is the order they are saved in: what an old save's missing
    /// fields meant, and the day that tests, stills and measured runs hold still. Only TS's own fields are members here. The
    /// ones this game adds are saved where they were first set and read by name, so a TS save writes back as the same text.
    /// </summary>
    public sealed partial class Settings
    {
        [JsonProperty("v")] public double Version { get; private set; } = 1;
        [JsonProperty("strapKeyDefault")] public double StrapKeyDefault { get; private set; } = 2;
        /// <summary>Settings > Audio > Effects, 0..1</summary>
        [JsonProperty("sfx")] public double SfxVolume { get; set; } = 0.8;
        /// <summary>Settings > Audio > Music, 0..1</summary>
        [JsonProperty("music")] public double MusicVolume { get; set; } = 0.5;
        /// <summary>Settings > Audio > Mute: both volumes count as 0</summary>
        [JsonProperty("mute")] public bool Muted { get; set; }
        [JsonProperty("musicSource")] public string MusicSource { get; set; } = "files";
        [JsonProperty("playlist")] public string Playlist { get; set; } = "Lofi hip-hop";
        [JsonProperty("playlistDefault")] public double PlaylistDefault { get; private set; } = 2;
        [JsonProperty("quality")] public string Quality { get; set; } = "medium";
        [JsonProperty("shadows")] public bool Shadows { get; set; } = true;
        [JsonProperty("csmExperimental")] public bool CsmExperimental { get; set; }
        [JsonProperty("clouds")] public string Clouds { get; set; } = "scattered";
        [JsonProperty("valleyFog")] public bool ValleyFog { get; set; }
        [JsonProperty("newSnow")] public string NewSnow { get; set; } = "none";
        [JsonProperty("snowDay")] public string SnowDay { get; set; } = "mid";
        [JsonProperty("snowDeform")] public bool SnowDeform { get; set; } = true;
        [JsonProperty("treeDensity")] public double TreeDensity { get; set; } = 0.6;
        [JsonProperty("forestDensity")] public double ForestDensity { get; set; } = 0.6;
        [JsonProperty("pixelRatio")] public double PixelRatio { get; set; } = 1;
        [JsonProperty("fov")] public double Fov { get; set; } = 68;
        [JsonProperty("targetFps")] public double TargetFps { get; set; } = 60;
        [JsonProperty("cachePacks")] public bool CachePacks { get; set; } = true;
        [JsonProperty("speedFov")] public bool SpeedFov { get; set; }
        [JsonProperty("camShake")] public bool CamShake { get; set; }
        [JsonProperty("speedLines")] public bool SpeedLines { get; set; }
        [JsonProperty("invertSteer")] public bool InvertSteer { get; set; }
        [JsonProperty("camera")] public string Camera { get; set; } = "chase";
        [JsonProperty("seeThroughTrees")] public bool SeeThroughTrees { get; set; } = true;
        [JsonProperty("keepBuiltData")] public bool KeepBuiltData { get; set; } = true;
        [JsonProperty("fpVignette")] public bool FpVignette { get; set; } = true;
        [JsonProperty("goggleStrength")] public double GoggleStrength { get; set; } = 0.05;
        [JsonProperty("goggleLens")] public string GoggleLens { get; set; } = "rose";
        [JsonProperty("lensStrength")] public double LensStrength { get; set; } = 1;
        [JsonProperty("fpShake")] public double FpShake { get; set; }
        [JsonProperty("showMarkers")] public bool ShowMarkers { get; set; } = true;
        [JsonProperty("showLabels")] public bool ShowLabels { get; set; } = true;
        [JsonProperty("roadsOnSnow")] public bool RoadsOnSnow { get; set; }
        [JsonProperty("liftLines")] public bool LiftLines { get; set; } = true;
        [JsonProperty("timeTrials")] public bool TimeTrials { get; set; }
        [JsonProperty("pressBalance")] public string PressBalance { get; set; } = "on";
        // a saved outfit or outrun fills in what it has over the default
        [JsonProperty("outfit", ObjectCreationHandling = ObjectCreationHandling.Reuse)]
        public Outfit Outfit { get; set; } = OutfitOf(OUTFIT_PRESETS["Snow day"]);
        [JsonProperty("discipline")] public string Discipline { get; set; } = "board";
        [JsonProperty("stance")] public string Stance { get; set; } = "regular";
        [JsonProperty("fallLine")] public string FallLine { get; set; } = "real";
        [JsonProperty("jumpMode")] public string JumpMode { get; set; } = "real";
        /// <summary>"pack", "now" or an hour as a double</summary>
        [JsonProperty("timeOfDay")] public object TimeOfDay { get; set; } = "pack";
        [JsonProperty("month")] public double Month { get; set; } = 2;
        [JsonProperty("units")] public string Units { get; set; } = "imperial";
        /// <summary>each action's key codes (KeyboardEvent.code), at most two; an action of a newer build stays in it</summary>
        [JsonProperty("keys")] public Dictionary<string, List<string>> KeyMap { get; set; } = MigrateKeys(null).keys;
        [JsonProperty("outrun", ObjectCreationHandling = ObjectCreationHandling.Reuse)]
        public OutrunOptions Outrun { get; set; } = new OutrunOptions();
        /// <summary>each action's controller buttons (standard-mapping indices), as <see cref="KeyMap"/></summary>
        [JsonProperty("padKeys")] public Dictionary<string, List<int>> PadMap { get; set; } = MigratePadKeys(null);
        [JsonProperty("inputView")] public bool InputView { get; set; }
        [JsonProperty("rumble")] public bool Rumble { get; set; } = true;
        [JsonProperty("vibration")] public double Vibration { get; set; } = 0.8;
        [JsonProperty("padDead")] public double PadDead { get; set; } = 0.18;
        [JsonProperty("padTrigDead")] public double PadTrigDead { get; set; } = 0.3;
        [JsonProperty("lookSens")] public double LookSens { get; set; } = 1;
        [JsonProperty("invertLookY")] public bool InvertLookY { get; set; }
        [JsonProperty("padTriggers")] public bool PadTriggers { get; set; }
        [JsonProperty("padLightbar")] public bool PadLightbar { get; set; } = true;
        [JsonProperty("padGyro")] public bool PadGyro { get; set; }
        [JsonProperty("gyroSens")] public double GyroSens { get; set; } = 1;
        [JsonProperty("reduceMotion")] public bool ReduceMotion { get; set; }
        [JsonProperty("uiScale")] public double UiScale { get; set; } = 1;

        /// <summary>a copy that shares nothing a change could reach but the window</summary>
        public Settings Copy()
        {
            var copy = (Settings)ShallowCopy();
            copy.Outfit = Outfit.Copy();
            copy.Outrun = Outrun.Copy();
            copy.KeyMap = KeyMap.ToDictionary(a => a.Key, a => a.Value.ToList());
            copy.PadMap = PadMap.ToDictionary(a => a.Key, a => a.Value.ToList());
            return copy;
        }
    }

    /// <summary>the Outrun mode's rows, by their saved words</summary>
    public sealed class OutrunOptions : SavedFields
    {
        [JsonProperty("difficulty")] public string Difficulty { get; set; } = "normal";
        [JsonProperty("escape")] public string Escape { get; set; } = "base";
        [JsonProperty("gentle")] public bool Gentle { get; set; }

        public OutrunOptions Copy() => (OutrunOptions)ShallowCopy();
    }
}
