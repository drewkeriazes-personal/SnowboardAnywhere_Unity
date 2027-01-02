using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Riding
{
    // inside the namespace, so a SnowboardAnywhere.Settings namespace (the tests') cannot shadow the type
    using Settings = SnowboardAnywhere.Game.UI.Settings;

    /// <summary>how much falling snow the Detail setting draws</summary>
    public enum FlakeDetail { Low, Medium, High }

    /// <summary>
    /// What the settings, the command line, the replay hour and the menu shot's held conditions make of the ride scene's
    /// look: the camera, lens, trees, snow and sky values RideScene hands to its systems. A pure function of its inputs;
    /// it reads no clock. Port of the mapping in game/src/states/Session.ts (applySettings, applySun).
    /// </summary>
    public sealed class SceneLook
    {
        /// <summary>the New snow setting as the snow cover 0..1 (TS Session NEW_SNOW)</summary>
        static readonly Dictionary<string, double> NewSnowCovers =
            new Dictionary<string, double> { ["none"] = 0, ["dusting"] = 0.25, ["6in"] = 0.6, ["powder"] = 1 };

        /// <summary>the camera a ride starts in: -cam fp over Settings > Camera</summary>
        public CameraMode StartCamera { get; private set; }
        /// <summary>degrees</summary>
        public float Fov { get; private set; }
        /// <summary>first person's own, corner to corner (<see cref="SettingsRows.FpFov"/>)</summary>
        public double FpFov { get; private set; }
        public bool SpeedFov { get; private set; }
        /// <summary>Reduce motion turns the camera shake off</summary>
        public bool CamShake { get; private set; }
        /// <summary>the grind camera and its slowing, off under Reduce motion</summary>
        public bool GrindCam { get; private set; }
        /// <summary>first person shake 0..1, 0 under Reduce motion</summary>
        public float FpShake { get; private set; }
        /// <summary>Reduce motion: the rider's balancing is half as big, and still when he is centred</summary>
        public bool CalmRider { get; private set; }
        /// <summary>how long his body takes to sway from edge to edge (s), 0 none</summary>
        public float BodySway { get; private set; }
        public float LookSpeed { get; private set; }
        public bool InvertLookY { get; private set; }
        public bool SeeThroughTrees { get; private set; }
        /// <summary>the goggle lens id: -lens over the setting, rose without either</summary>
        public string Lens { get; private set; }
        public float LensStrength { get; private set; }
        /// <summary>the sun's glare in the goggles, at every quality; not under -nogoggleglare</summary>
        public bool GoggleGlare { get; private set; }
        /// <summary>0.25..1</summary>
        public float TreeDensity { get; private set; }
        /// <summary>0..1</summary>
        public float Forest { get; private set; }
        public bool Shadows { get; private set; }
        /// <summary>the mountains' shade, with the Shadows setting; not under -nomountainshade</summary>
        public bool MountainShade { get; private set; }
        /// <summary>the clouds' shade, at every quality: one small map; not under -nocloudshade</summary>
        public bool CloudShade { get; private set; }
        /// <summary>the board's dents in the snow: the setting, not on Low, not under -nodeform</summary>
        public bool Deform { get; private set; }
        /// <summary>the glow round bright snow: not on Low</summary>
        public bool SnowGlare { get; private set; }
        /// <summary>the trees' near cards: off for -lowgfx on Low (the software-GPU runs: LOD1 cones from the camera out)</summary>
        public bool TreeLod0 { get; private set; }
        /// <summary>buildings' chimneys, balconies and woodwork, and relief on everything built: off on Low</summary>
        public bool BuiltDetail { get; private set; }
        public FlakeDetail Flakes { get; private set; }
        public bool RoadsOnSnow { get; private set; }
        public bool LiftLines { get; private set; }
        public bool ShowMarkers { get; private set; }
        /// <summary>the New snow setting as a cover 0..1, where a ride starts before a storm adds to it</summary>
        public double NewSnow { get; private set; }

        /// <summary>the sky clock's mode: the replay's hour or the Time of day setting</summary>
        public SkyClock.Mode Clock { get; private set; }
        /// <summary>the hour, under <see cref="SkyClock.Mode.Hour"/> only, and null for a preset</summary>
        public double? Hour { get; private set; }
        /// <summary>Golden hour or Night: an hour the sky clock solves from the resort's sun</summary>
        public SkyClock.Preset Preset { get; private set; }
        /// <summary>Settings > Clock: game hours a real hour (0 stopped)</summary>
        public double ClockSpeed { get; private set; }
        /// <summary>1..12; a saved month outside that is February</summary>
        public int Month { get; private set; }
        /// <summary>-weather over Settings > Weather, scattered for a name it does not know</summary>
        public Cover Cover { get; private set; }
        public bool ValleyFog { get; private set; }
        public SnowDay Day { get; private set; }

        static SkyClock.Preset PresetOf(object tod) =>
            tod as string == SettingsRows.GoldenHour ? SkyClock.Preset.GoldenHour
            : tod as string == SettingsRows.Night ? SkyClock.Preset.Night : SkyClock.Preset.None;

        /// <summary>the New snow setting's value as a cover 0..1 (none for a value this build does not know)</summary>
        public static double NewSnowCover(string newSnow) => NewSnowCovers.TryGetValue(newSnow ?? "none", out var c) ? c : 0;

        /// <summary>
        /// `held`: the menu shot's conditions, drawn over the six settings they name (TS `shotCond ?? settings`). The shot's
        /// weather wins over -weather too (TS currentWeather); -valleyfog still forces the fog on. `night`: the Night preset over
        /// the Time of day setting.
        /// </summary>
        public static SceneLook Of(Settings s, GameOptions o, double? replayHour, ShotConditions held = null,
            bool night = false)
        {
            bool reduceMotion = s.on("reduceMotion");
            string quality = s.str("quality");
            object tod = replayHour ?? (held != null ? held.Hour ?? (object)"pack" : night ? SettingsRows.Night : s["timeOfDay"]);
            int month = held?.Month ?? (int)s.num("month");
            return new SceneLook
            {
                StartCamera = o.Cam == CamOption.FirstPerson ? CameraMode.fp
                    : WireText.ParseOr(s.str("camera"), CameraMode.chase),
                Fov = (float)s.num("fov"),
                FpFov = SettingsRows.FpFov(s),
                SpeedFov = s.on("speedFov"),
                CamShake = s.on("camShake") && !reduceMotion,
                GrindCam = SettingsRows.GrindCam(s) && !reduceMotion,
                FpShake = reduceMotion ? 0 : (float)s.num("fpShake"),
                CalmRider = reduceMotion,
                BodySway = SettingsRows.BodySway(s) ? (float)SettingsRows.BodySwayTime(s) : 0,
                LookSpeed = (float)s.num("lookSens"),
                InvertLookY = s.on("invertLookY"),
                SeeThroughTrees = s.on("seeThroughTrees"),
                Lens = o.Lens ?? s.str("goggleLens") ?? "rose",
                LensStrength = (float)s.num("lensStrength"),
                GoggleGlare = !o.NoGoggleGlare,
                TreeDensity = Math.Clamp((float)s.num("treeDensity"), 0.25f, 1f),
                Forest = Math.Clamp((float)s.num("forestDensity"), 0f, 1f),
                Shadows = s.on("shadows"),
                MountainShade = s.on("shadows") && !o.NoMountainShade,
                CloudShade = !o.NoCloudShade,
                Deform = s.on("snowDeform") && quality != "low" && !o.NoDeform,
                SnowGlare = quality != "low",
                BuiltDetail = quality != "low",
                TreeLod0 = !(o.LowGfx && quality == "low"),
                Flakes = quality == "high" ? FlakeDetail.High : quality == "medium" ? FlakeDetail.Medium : FlakeDetail.Low,
                RoadsOnSnow = s.on("roadsOnSnow") || o.RoadsOnSnow,
                LiftLines = s.on("liftLines"),
                ShowMarkers = s.on("showMarkers"),
                NewSnow = NewSnowCover(held?.NewSnow ?? s.str("newSnow")),
                Clock = tod is double || PresetOf(tod) != SkyClock.Preset.None ? SkyClock.Mode.Hour
                    : tod as string == "now" ? SkyClock.Mode.Now : SkyClock.Mode.Pack,
                Hour = tod as double?,
                Preset = PresetOf(tod),
                ClockSpeed = s.num("dayClock") > 0 ? s.num("dayClock") : 0, // NaN or below 0: stopped
                Month = month >= 1 && month <= 12 ? month : 2,
                Cover = held?.Clouds ?? Weather.Parse(o.Cover ?? s.str("clouds") ?? "scattered") ?? Cover.Scattered,
                ValleyFog = (held?.ValleyFog ?? s.on("valleyFog")) || o.ValleyFog,
                Day = held?.Day ?? WireText.ParseOr(s.str("snowDay"), SnowDay.mid),
            };
        }
    }
}
