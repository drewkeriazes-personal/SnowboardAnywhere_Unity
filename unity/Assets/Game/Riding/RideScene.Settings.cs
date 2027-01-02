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
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The ride scene's half of the settings (TS Session applySettings) and the conditions it draws: the sun, weather and
    /// day's snow. What each setting means for the scene is SceneLook's; this half hands it to the scene's systems.
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>the settings onto the scene: "init" once, then the name of each setting that changed</summary>
        public void ApplySettings(Settings s, string what)
        {
            bool all = what == "init" || what == "reset";
            _settings = s;
            if (_furniture != null) _furniture.Metric = s.metric;
            if (_shotHold.Picked(what) is double before) _snowCover = before; // the player's conditions from here
            // picking the setting ends the option laid over it (TS Session.ts clears ?weather on a Weather pick; ?lens is
            // TS's boot-time Goggle lens, so a later pick wins); the reset re-applies through OnOption, then below
            if (what == "clouds") _options.Reset("weather");
            if (what == "goggleLens" || what == "outfit" || what == "reset") _options.Reset("lens");
            if (what == "timeOfDay" || what == "reset") _night = false;
            var look = Look();
            if (all) RideCamera.StartMode = look.StartCamera;
            if (what == "camera" || what == "reset") RideCamera.SetMode(look.StartCamera);
            _fov = look.Fov;
            ApplyFpLens();
            _speedFov = look.SpeedFov;
            _camShake = look.CamShake; // Reduce motion: no shakes (and no speed lines, RideOverlays)
            _fpShake = look.FpShake;
            _grindCam = look.GrindCam;
            _view.CalmBalance = look.CalmRider;
            _vfx.ReduceMotion = look.CalmRider;
            ApplyLead();
            (RideCamera.LookSpeed, RideCamera.InvertLookY) = (look.LookSpeed, look.InvertLookY);
            _seeThroughTrees = look.SeeThroughTrees;
            _lens.Setting = look.Lens;
            _lens.Strength = look.LensStrength;
            _lens.Glare = look.GoggleGlare;
            Trees.density = look.TreeDensity;
            Trees.forest = look.Forest;
            Trees.castShadows = look.Shadows;
            Mountains.On = look.MountainShade;
            _deform.enabled = look.Deform;
            Sky.Glare = look.SnowGlare;
            Sky.CloudShadows = look.CloudShade;
            Sky.SkySides = !_options.NoSkySide;
            Sky.BrightSide = _options.BrightSide;
            BuiltLook.Plain = !look.BuiltDetail;
            if (_buildings != null) _buildings.Detailed = look.BuiltDetail;
            Trees.lod0 = look.TreeLod0;
            _vfx.Flakes = look.Flakes == FlakeDetail.High ? FallingSnow.High
                : look.Flakes == FlakeDetail.Medium ? FallingSnow.Medium : FallingSnow.Low;
            _roads.SetOnSnow(look.RoadsOnSnow);
            _liftLines?.SetEnabled(look.LiftLines);
            _lifts?.Markers.SetActive(look.ShowMarkers);
            if (Trial != null)
            {
                Trial.Ghost.Style = GhostStyles.Parse(s.str("ghostStyle"));
                Trial.Ghost.Abilities = s.on("ghostAbilities");
            }
            if (all || what == "newSnow") _snowCover = look.NewSnow;
            ApplyConditions(look);
            _sounds.SetVolume(s.SfxVolume, s.Muted);
            World.Level = s.AmbienceVolume;
            ApplyForestSound();
            ApplyBoardSound();
            _sounds.Audio.Board.RiderVoice.On = s.RiderVoice;
            _music.Apply(s.MusicVolume, s.Muted, s.str("musicSource"), s.str("playlist"));
            if (all || what == "keys" || what == "padKeys") ApplyKeys(s);
        }

        /// <summary>the look of the settings as they stand, with the command line and the replay's hour over them</summary>
        SceneLook Look() => SceneLook.Of(_settings, _options, _replayHour, _shotHold.Held, _night);

        readonly ShotHold _shotHold = new ShotHold();

        /// <summary>the menu's shot conditions drawn over the settings until <see cref="ReleaseConditions"/> or a condition pick</summary>
        public void HoldConditions(ShotConditions c) => Redraw(_shotHold.Hold(c, _snowCover));

        /// <summary>the player's conditions back (the menu goes)</summary>
        public void ReleaseConditions() => Redraw(_shotHold.Release());

        /// <summary>the conditions held now, or null</summary>
        public ShotConditions HeldConditions => _shotHold.Held;

        void Redraw(double? cover)
        {
            if (cover is not double c) return;
            _snowCover = c;
            if (_settings != null) ApplyConditions(Look());
        }

        /// <summary>Settings > Controls' keys the scene reads itself: the camera's and Next track (the ride's are RideFlow's)</summary>
        void ApplyKeys(Settings s)
        {
            string[] P(string action) => Bindings.Paths(s, action);
            RideCamera.Bindings = new CameraBindings(P("camera"), P("glance"), P("look"), P("fly"));
            _music.BindTrack(P("track"));
        }

        /// <summary>a live option set or reset from the dev console (or a settings pick): the scene takes it now</summary>
        void OnOption(string name)
        {
            if (_settings == null) return; // before the first ApplySettings, which reads them all
            switch (name)
            {
                case "time":
                    Sky.Clock.SetTime(_options.TimeNow, _options.Hour);
                    ApplyConditions(Look());
                    break;
                case "weather":
                case "valleyfog":
                    ApplyConditions(Look());
                    break;
                case "lens": _lens.Setting = Look().Lens; break;
                case "nogoggleglare": _lens.Glare = Look().GoggleGlare; break;
                case "nodeform": _deform.enabled = Look().Deform; break;
                case "nomountainshade": Mountains.On = Look().MountainShade; break;
                case "nocloudshade": Sky.CloudShadows = Look().CloudShade; break;
                case "noskyside": Sky.SkySides = !_options.NoSkySide; break;
                case "brightSide": Sky.BrightSide = _options.BrightSide; break;
                case "skyShade":
                case "noskyshade": ApplySkyShade(); break;
                case "noforestsound": ApplyForestSound(); break;
                case "oldsnow":
                case "groomed": ApplyBoardSound(); break;
                case "debug": TerrainLod.SetMogulDebug(_options.DebugMoguls); break;
                case "farRock": TerrainRelief.SetFarRock(WinterRockMap.Parse(_options.FarRock)); break;
                case "cam": RideCamera.SetMode(Look().StartCamera); break;
                case "closeCam": RideCamera.CloseView = CloseCamOption(); break;
                case "fpLens": ApplyFpLens(); break;
                case "grindCam": RideCamera.GrindView = GrindCamOption(); break;
                case "lead": ApplyLead(); break;
            }
        }

        /// <summary>the replay viewer's hour over the Time of day setting, or null to give the setting back (TS applySun)</summary>
        public void SetReplayHour(double? hour)
        {
            _replayHour = hour;
            if (_settings != null) ApplyConditions(Look());
        }

        double? _replayHour;

        /// <summary>night over the Time of day setting, which stays as saved, until that is picked or this is let go</summary>
        public void HoldNight(bool on)
        {
            if (!on && !_night) return;
            _night = on;
            if (on) Sky.Clock.RestartDay(); // a running day may have come round to morning
            if (_settings != null) ApplyConditions(Look());
        }

        bool _night;

        /// <summary>the new snow, 0..1: the New snow setting, grown by a storm or flurries as you ride (never melting)</summary>
        double _snowCover;
        /// <summary>the hours the trees have shed since it last snowed in this session (none until it snows)</summary>
        readonly StormClock _sinceSnow = new StormClock();
        readonly SkiLineDay _skiLines = new SkiLineDay();
        /// <summary>the cover the moguls, wells and snowpack were last set for</summary>
        double _snowpackCover = double.NaN;
        /// <summary>the top of the resort (m) for the rider's snow, fixed once the lifts are built</summary>
        double _resortTop;
        Cover _cover = Cover.Scattered;
        SnowDay _day = SnowDay.mid;

        /// <summary>the new snow now, 0..1 (the setting, grown in a storm)</summary>
        public double SnowCover => _snowCover;

        /// <summary>
        /// The conditions drawn (TS applySun, the weather and RideFrame.snowDay): the sun's hour and month, the weather, the
        /// snow of the day under the board, on the rock, groomers and trees, in the mogul fields and tree wells, and how
        /// fast old tracks fill in.
        /// </summary>
        void ApplyConditions(SceneLook look)
        {
            var clock = Sky.Clock;
            clock.Month = look.Month; // first: a preset's hour is solved in it
            clock.Speed = look.ClockSpeed;
            // the replay viewer's hour is held over the day, so closing it gives the running day back where it was
            clock.HeldHour = _replayHour;
            if (_replayHour == null)
            {
                clock.Setting = look.Clock;
                if (look.Hour is double h) clock.SettingHour = h;
                else if (look.Preset != SkyClock.Preset.None) clock.SettingHour = clock.PresetHour(look.Preset, DateTime.UtcNow.Year);
            }
            _cover = look.Cover;
            Sky.SetWeather(_cover, look.ValleyFog); // applies the clock too
            _lens.Weather = Weather.Names[(int)_cover];
            _tracks.fillRate = DaySnow.TrackFillRate(_cover);
            _day = look.Day;
            _vfx.Dry = DaySnow.Dry(_day, _cover);
            ApplySnowpack(); // every input of it may have changed
            ApplyDaySnow(); // the first frame has it too
        }

        /// <summary>the day hours the clock moved on the last frame (0 off the ride, or with the clock stopped)</summary>
        public double DayHoursThisFrame { get; private set; }

        /// <summary>
        /// A frame of the day, before the light is pushed: the clock runs while riding only (not paused, not under the
        /// menu's shot, not in the replay viewer, which holds its own hour), the sun follows it, and the lamps and the goggles' Auto
        /// lens read the true sun (the main light is the moon at night)
        /// </summary>
        void DayFrame(RideView view, float dt)
        {
            DayHoursThisFrame = view == RideView.Riding ? Sky.Clock.Advance(dt) : 0;
            Sky.Follow(_cam.transform.position);
            _lens.SunHeight = (float)Math.Sin(Sky.TrueSunElevation * Math.PI / 180);
            _props?.lamps.SetSun(Sky.TrueSunElevation);
        }

        /// <summary>the month the season is in: the live clock's, else Settings > Month (TS snowDay's `d`)</summary>
        int SeasonMonth => Sky.Clock.Live ? DateTime.UtcNow.Month : Sky.Clock.Month;

        /// <summary>
        /// What the new snow and the season set (TS RideFrame.snowDay): the mogul fields softened by new snow, their creep
        /// through the season, and the snowpack the wells, shrubs, rocks and the ground read
        /// </summary>
        void ApplySnowpack()
        {
            _snowpackCover = _snowCover;
            int seasonMonth = SeasonMonth;
            Terrain.SetMoguls(_options.NoMoguls ? 0 : DaySnow.BumpsLeft(_snowCover), TerrainMoguls.SeasonCreep(seasonMonth, DateTime.UtcNow.Year));
            Terrain.Wells.Sim.setSnow(Snowpack.snowpackState(seasonMonth, _day, _snowCover), _day);
            // the shrubs and rocks sink into the season's snowpack (-snowdepth sets one depth everywhere), it hides the ground's
            // rock, drawn and ridden, and far off the plants show through where it is thin
            var snowpack = Snowpack.snowpackState(seasonMonth, _day, _snowCover, _options.SnowDepth);
            Shrubs.SetSnowpack(snowpack);
            Rocks.SetSnowpack(snowpack);
            Session.Ground.Snow = snowpack;
            TerrainLook.SetSnowpack(snowpack);
            // the trees and their trunks sink into its settled part (a storm's new snow leaves them as they are)
            Trees.burial = Trees.knobs.SnowBurial ? TreeBurial.For(Session.Pack, Trees.burial, snowpack) : null;
            Session.Trees.Burial = Trees.burial;
        }

        /// <summary>
        /// A frame of the weather (not while paused, as TS's pause runs no frame): falling snow adds new snow, and
        /// what reads it follows
        /// </summary>
        void GrowSnow(double dt)
        {
            _snowCover = DaySnow.Grow(_snowCover, _cover, dt);
            _sinceSnow.Step(Weather.FallingSnow(_cover) > 0, dt * StormClock.StandInHoursPerSecond);
            if (_snowCover != _snowpackCover) ApplySnowpack();
        }

        /// <summary>
        /// The day's snow, each frame (TS RideFrame.snowDay; a live clock moves the hour): under the board, burying the
        /// rock to the lee of the falling snow's wind, the groomers skied out through the day, and the snow on the trees
        /// (heavy after a storm and mid-winter, melting back on the sun side late on a clear day, snow ghosts high up
        /// in deep winter).
        /// </summary>
        void ApplyDaySnow()
        {
            using var mark = FrameMarks.Of("day snow");
            double hour = Sky.Clock.Hour(DateTime.UtcNow);
            DaySnow.SetWorld(Session.Rider.SnowWorld, hour, _cover, _snowCover, _day, Session.Pack.Meta.ZMin, _resortTop);
            TerrainLook.SetIce(Session.Rider.SnowWorld);
            TerrainLook.SetSnowCover(_snowCover, _vfx.Snow.Wind.x, _vfx.Snow.Wind.y);
            TerrainLook.SetSkied(DaySnow.Skied(hour, _day, _snowCover), DaySnow.Spring(_day));
            var (from, to) = _skiLines.At(hour, _cover);
            SkiLineMap.SetDay(from, to, _snowCover);
            // the menu's recorded riders rode smooth groomers
            bool smooth = _options.NoMoguls || HeldConditions != null;
            Terrain.SetAfternoon(smooth ? 0 : DaySnow.Bumps(hour, _snowCover, Session.Rider.JumpMode));
            var snow = TreeSnowDay.OfDay(_snowCover, _day, SeasonMonth, hour, DaySnow.Clear(_cover), _wind.DaySpeed(_cover),
                _sinceSnow.Hours);
            Trees.SetSnow(snow);
            _treeStorm = snow.Storm * snow.Keep; // the storm's snow still on the stand: the unloads tail off as the trees shed
            _treeWarmth = TreeSnowDay.UnloadWarmth(_day, hour, DaySnow.Clear(_cover));
        }
    }
}
