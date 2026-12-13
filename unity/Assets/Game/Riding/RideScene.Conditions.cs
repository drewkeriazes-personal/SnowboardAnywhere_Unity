using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The conditions drawn (TS Session applySun and the weather, RideFrame.snowDay): the sun, weather and day's snow</summary>
    public sealed partial class RideScene
    {
        /// <summary>TS Session NEW_SNOW: the New snow setting as the snow cover 0..1 (FEAT-105)</summary>
        static readonly Dictionary<string, double> NewSnowCover =
            new Dictionary<string, double> { ["none"] = 0, ["dusting"] = 0.25, ["6in"] = 0.6, ["powder"] = 1 };

        /// <summary>the new snow, 0..1: the New snow setting, grown by a storm or flurries as you ride (never melting)</summary>
        double _snowCover;
        /// <summary>the cover the moguls, wells and snowpack were last set for</summary>
        double _snowpackCover = double.NaN;
        /// <summary>the top of the resort (m) for the rider's snow, fixed once the lifts are built</summary>
        double _resortTop;
        Cover _cover = Cover.Scattered;
        SnowDay _day = SnowDay.mid;

        /// <summary>the new snow now, 0..1 (the setting, grown in a storm)</summary>
        public double SnowCover => _snowCover;

        /// <summary>
        /// The conditions drawn (TS applySun, the weather and RideFrame.snowDay): the sun's hour and month, the weather (the
        /// command line's -weather and -valleyfog over the setting), the snow of the day under the board, on the rock,
        /// groomers and trees, in the mogul fields and tree wells, and how fast old tracks fill in.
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
            _day = Enum.TryParse(s.str("snowDay"), out SnowDay d) ? d : SnowDay.mid;
            ApplySnowpack(); // every input of it may have changed
            ApplyDaySnow(); // the first frame has it too
        }

        /// <summary>the month the season is in: the live clock's, else Settings > Month (TS snowDay's `d`)</summary>
        int SeasonMonth => Sky.Clock.Live ? DateTime.UtcNow.Month : Sky.Clock.Month;

        /// <summary>
        /// What the new snow and the season set (TS RideFrame.snowDay): the mogul fields softened by new snow, their creep
        /// through the season, and the snowpack the wells, shrubs and the far ground read
        /// </summary>
        void ApplySnowpack()
        {
            _snowpackCover = _snowCover;
            int seasonMonth = SeasonMonth;
            Terrain.SetMoguls(_options.NoMoguls ? 0 : 1 - 0.6 * _snowCover, TerrainMoguls.SeasonCreep(seasonMonth, DateTime.UtcNow.Year));
            Terrain.Wells.Sim.setSnow(Snowpack.snowpackState(seasonMonth, _day, _snowCover), _day);
            // the shrubs sink into the season's snowpack (-snowdepth sets one depth everywhere), and far off the plants show
            // through where it is thin
            var snowpack = Snowpack.snowpackState(seasonMonth, _day, _snowCover, _options.SnowDepth);
            Shrubs.SetSnowpack(snowpack);
            TerrainLook.SetSnowpack(snowpack);
        }

        /// <summary>
        /// A frame of the weather (not while paused, as TS's pause runs no frame): a storm or flurries add new snow, and
        /// what reads it follows
        /// </summary>
        void GrowSnow(double dt)
        {
            _snowCover = DaySnow.Grow(_snowCover, _cover, dt);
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
            double hour = Sky.Clock.Hour(DateTime.UtcNow);
            DaySnow.SetWorld(Session.Rider.SnowWorld, hour, _cover, _snowCover, _day, Session.Pack.Meta.ZMin, _resortTop);
            TerrainLook.SetSnowCover(_snowCover, _vfx.Snow.Wind.x, _vfx.Snow.Wind.y);
            TerrainLook.SetSkied(DaySnow.Skied(hour, _day, _snowCover), DaySnow.Spring(_day));
            var (load, melt, ghost) = TreeSnowDay.OfDay(_snowCover, _day, SeasonMonth, hour, DaySnow.Clear(_cover));
            (Trees.snowLoad, Trees.snowMelt, Trees.snowGhost) = ((float)load, (float)melt, (float)ghost);
        }
    }
}
