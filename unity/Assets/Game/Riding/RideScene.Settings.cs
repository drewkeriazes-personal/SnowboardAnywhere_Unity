using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Roads;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's half of the settings (TS Session applySettings) and the conditions it draws.</summary>
    public sealed partial class RideScene
    {
        /// <summary>the settings onto the scene: "init" once, then the name of each setting that changed</summary>
        public void ApplySettings(Settings s, string what)
        {
            bool all = what == "init" || what == "reset";
            _settings = s;
            // picking the setting ends the option laid over it (TS Session.ts clears ?weather on a Weather pick; ?lens is
            // TS's boot-time Goggle lens, so a later pick wins); the reset re-applies through OnOption, then below
            if (what == "clouds") _options.Reset("weather");
            if (what == "goggleLens" || what == "outfit" || what == "reset") _options.Reset("lens");
            if (all) RideCamera.StartMode = StartCamera(s);
            _fov = (float)s.num("fov");
            _speedFov = s.on("speedFov");
            _camShake = s.on("camShake") && !s.on("reduceMotion"); // Reduce motion: no shakes (and no speed lines, RideOverlays)
            _fpShake = s.on("reduceMotion") ? 0 : (float)s.num("fpShake");
            (RideCamera.LookSpeed, RideCamera.InvertLookY) = ((float)s.num("lookSens"), s.on("invertLookY"));
            _seeThroughTrees = s.on("seeThroughTrees");
            _lens.Setting = LensSetting(s);
            _lens.Strength = (float)s.num("lensStrength");
            Trees.density = Mathf.Clamp((float)s.num("treeDensity"), 0.25f, 1);
            Trees.forest = Mathf.Clamp01((float)s.num("forestDensity"));
            Trees.castShadows = s.on("shadows");
            _deform.enabled = DeformOn(s);
            // the software-GPU runs: LOD1 cones from the camera out on the Low preset, no LOD0 cards
            Trees.lod0 = !(_options.LowGfx && s.str("quality") == "low");
            _vfx.Flakes = s.str("quality") == "high" ? FallingSnow.High : s.str("quality") == "medium" ? FallingSnow.Medium : FallingSnow.Low;
            _roads.SetOnSnow(s.on("roadsOnSnow") || _options.RoadsOnSnow);
            _liftLines?.SetEnabled(s.on("liftLines"));
            _lifts?.Markers.SetActive(s.on("showMarkers"));
            // shortcut: the storm's new snow does not grow as you ride, and the trees keep TreeRenderer's default snow (TS treeSnowState), #173
            if (all || what == "newSnow") _snowCover = NewSnowCover.TryGetValue(s.str("newSnow") ?? "none", out var c) ? c : 0;
            ApplyConditions(s);
            _music.Apply(s.num("music"), s.on("mute"), s.str("musicSource"), s.str("playlist"));
            if (all || what == "keys" || what == "padKeys") ApplyKeys(s);
        }

        /// <summary>Settings > Controls' keys the scene reads itself: the camera's and Next track (the ride's are RideFlow's)</summary>
        void ApplyKeys(Settings s)
        {
            string[] P(string action) => Bindings.Paths(s, action);
            RideCamera.Bindings = new CameraBindings(P("camera"), P("glance"), P("look"), P("fly"));
            _music.BindTrack(P("track"));
        }

        /// <summary>-cam fp over Settings > Camera (TS Session.ts)</summary>
        CameraMode StartCamera(Settings s) =>
            _options.Cam == CamOption.FirstPerson ? CameraMode.fp : Enum.TryParse(s.str("camera"), out CameraMode m) ? m : CameraMode.chase;

        string LensSetting(Settings s) => _options.Lens ?? s.str("goggleLens") ?? "rose";

        bool DeformOn(Settings s) => s.on("snowDeform") && s.str("quality") != "low" && !_options.NoDeform;

        /// <summary>a live option set or reset from the dev console (or a settings pick): the scene takes it now</summary>
        void OnOption(string name)
        {
            if (_settings == null) return; // before the first ApplySettings, which reads them all
            switch (name)
            {
                case "time":
                    Sky.Clock.SetTime(_options.TimeNow, _options.Hour);
                    ApplyConditions(_settings);
                    break;
                case "weather":
                case "valleyfog":
                    ApplyConditions(_settings);
                    break;
                case "lens": _lens.Setting = LensSetting(_settings); break;
                case "nodeform": _deform.enabled = DeformOn(_settings); break;
                case "debug": TerrainLod.SetMogulDebug(_options.DebugMoguls); break;
                case "cam": RideCamera.SetMode(StartCamera(_settings)); break;
            }
        }

        /// <summary>the replay viewer's hour over the Time of day setting, or null to give the setting back (TS applySun)</summary>
        public void SetReplayHour(double? hour)
        {
            _replayHour = hour;
            if (_settings != null) ApplyConditions(_settings);
        }

        double? _replayHour;

        /// <summary>
        /// The conditions drawn (TS applySun, the weather and RideFrame.snowDay): the sun's hour and month, the weather (the
        /// command line's -weather and -valleyfog over the setting), the snow of the day under the board, on the rock and
        /// groomers, in the mogul fields and tree wells, and how fast old tracks fill in.
        /// </summary>
        void ApplyConditions(Settings s)
        {
            var clock = Sky.Clock;
            object tod = _replayHour ?? s["timeOfDay"];
            clock.Setting = tod is double hour ? SkyClock.Mode.Hour : tod as string == "now" ? SkyClock.Mode.Now : SkyClock.Mode.Pack;
            if (tod is double h) clock.SettingHour = h;
            int month = (int)s.num("month");
            clock.Month = month >= 1 && month <= 12 ? month : 2;
            var cover = _cover = Weather.Parse(_options.Cover ?? s.str("clouds") ?? "scattered") ?? Cover.Scattered;
            Sky.SetWeather(cover, s.on("valleyFog") || _options.ValleyFog); // applies the clock too
            _lens.Weather = Weather.Names[(int)cover];
            _tracks.fillRate = DaySnow.TrackFillRate(cover);

            var day = _day = Enum.TryParse(s.str("snowDay"), out SnowDay d) ? d : SnowDay.mid;
            var now = DateTime.UtcNow;
            int seasonMonth = clock.Live ? now.Month : clock.Month;
            Terrain.SetMoguls(_options.NoMoguls ? 0 : 1 - 0.6 * _snowCover, TerrainMoguls.SeasonCreep(seasonMonth, now.Year));
            Terrain.Wells.Sim.setSnow(Snowpack.snowpackState(seasonMonth, day, _snowCover), day);
            // the shrubs sink into the season's snowpack (-snowdepth sets one depth everywhere), and far off the plants show
            // through where it is thin
            var snowpack = Snowpack.snowpackState(seasonMonth, day, _snowCover, _options.SnowDepth);
            Shrubs.SetSnowpack(snowpack);
            TerrainLook.SetSnowpack(snowpack);
            ApplyDaySnow(); // the first frame has it too
        }

        /// <summary>
        /// The day's snow, each frame (TS RideFrame.snowDay; a live clock moves the hour): under the board, burying the
        /// rock to the lee of the falling snow's wind, and the groomers skied out through the day.
        /// </summary>
        void ApplyDaySnow()
        {
            double hour = Sky.Clock.Hour(DateTime.UtcNow);
            DaySnow.SetWorld(Session.Rider.SnowWorld, hour, _cover, _snowCover, _day, Session.Pack.Meta.ZMin, _resortTop);
            TerrainLook.SetSnowCover(_snowCover, _vfx.Snow.Wind.x, _vfx.Snow.Wind.y);
            TerrainLook.SetSkied(DaySnow.Skied(hour, _day, _snowCover), DaySnow.Spring(_day));
        }
    }
}
