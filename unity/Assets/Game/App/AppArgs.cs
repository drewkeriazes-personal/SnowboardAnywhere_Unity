using System.IO;
using SnowboardAnywhere.Game.Options;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The App's command line (a player or the Editor). `-menuStill &lt;png&gt; [-menuStillAt &lt;s&gt;]` saves the screen once the
    /// menu (or the first-run screen) has been up that long, then quits; `-menuPicker` opens Change resort once the menu is
    /// live; `-mapStill &lt;dir&gt;` saves the map and the mountain view; `-hudStill` and `-uiStill` are
    /// <see cref="HudStill"/> and <see cref="UiStill"/>; `-gearStill` is <see cref="GearStill"/>;
    /// `-outrunSeed n` fixes every Outrun run's seed; `-inputView` turns
    /// the input display on whatever the setting says; `-perf` is <see cref="PerfRun"/>;
    /// `-pipeStills` is <see cref="PipeStills"/>, `-pumpStills` <see cref="PumpStills"/>, `-fpStills` <see cref="FpStills"/>,
    /// `-meetStills` <see cref="MateStills"/> and `-gaugeStills` <see cref="GaugeStills"/>;
    /// `-yetiStills` is <see cref="YetiStills"/>; `-loadFrames` is
    /// <see cref="LoadFrames"/>.
    /// </summary>
    sealed class AppArgs
    {
        readonly GameOptions _options;

        public ScreenStill MenuStill { get; }
        public bool MenuPicker { get; }
        public string MapStillDir { get; }
        public HudStill HudStill { get; }
        public UiStill UiStill { get; }
        public GearStill GearStill { get; }
        public PerfRun Perf { get; }
        public PipeStills PipeStills { get; }
        public PumpStills PumpStills { get; }
        public MateStills MateStills { get; }
        public FpStills FpStills { get; }
        public GaugeStills GaugeStills { get; }
        public YetiStills YetiStills { get; }
        /// <summary>a scripted run on the default settings that saves nothing of the player's, as a test does</summary>
        public bool Scripted => Perf != null || PipeStills != null || PumpStills != null || FpStills != null || MateStills != null
            || GaugeStills != null || GearStill != null || YetiStills != null;
        public LoadFrames LoadFrames { get; }
        public uint? OutrunSeed { get; }
        /// <summary>live: the dev console may turn it on or off mid-ride</summary>
        public bool InputView => _options.InputView;
        /// <summary>a still that compares against TS at a device pixel ratio of 1</summary>
        public bool AnyStill => MenuStill != null || MapStillDir != null || HudStill != null || UiStill != null || GearStill != null;

        public AppArgs(GameOptions options, float menuStillAt)
        {
            _options = options;
            if (options.MenuStill is string still) MenuStill = new ScreenStill(still, (float)(options.MenuStillAt ?? menuStillAt));
            MenuPicker = options.MenuPicker;
            MapStillDir = options.MapStill;
            OutrunSeed = options.OutrunSeed;
            HudStill = HudStill.FromOptions(options);
            UiStill = options.UiStill is string dir ? new UiStill(dir) : null;
            GearStill = options.GearStill is string gear ? new GearStill(gear) : null;
            Perf = PerfRun.FromOptions(options);
            PipeStills = PipeStills.FromOptions(options);
            PumpStills = PumpStills.FromOptions(options);
            MateStills = MateStills.FromOptions(options);
            FpStills = FpStills.FromOptions(options);
            GaugeStills = GaugeStills.FromOptions(options);
            YetiStills = YetiStills.FromOptions(options);
            LoadFrames = options.LoadFrames is string frames ? new LoadFrames(frames) : null;
        }
    }

    /// <summary>-menuStill: the screen once the menu (or the first-run screen) has been up long enough, then quit</summary>
    sealed class ScreenStill
    {
        readonly string _path;
        readonly float _at;
        int _frames = -1;

        public ScreenStill(string path, float at)
        {
            _path = path;
            _at = at;
        }

        /// <summary>once a frame, `t` seconds after the screen went up; `what` and `detail` go in the log line</summary>
        public void Frame(double t, string what, string detail = "")
        {
            if (_frames < 0 && t >= _at)
            {
                ScreenCapture.CaptureScreenshot(_path);
                Debug.Log($"App: {what} still {_path} at {t:F1} s{detail}");
                _frames = 0;
            }
            else if (_frames >= 0 && ++_frames > 3) Application.Quit();
        }
    }
}

    /// <summary>
    /// -loadFrames &lt;dir&gt;: what a load shows, as it shows it (the menu's still, its crossfade to the live view), where the
    /// stills above wait for the menu to settle. The screen every <see cref="Every"/>th frame from boot, until
    /// <see cref="After"/> s after the menu goes live, then quit. It keeps the player's own profile and kept still.
    /// </summary>
    sealed class LoadFrames
    {
        const int Every = 10;
        const float After = 3;

        readonly string _dir;
        int _frame;
        float _liveAt = -1;

        public LoadFrames(string dir)
        {
            _dir = dir;
            Directory.CreateDirectory(dir);
        }

        public void Live() => _liveAt = Time.realtimeSinceStartup;

        /// <summary>once a frame from boot; the file name carries the frame and the seconds since launch</summary>
        public void Frame()
        {
            float now = Time.realtimeSinceStartup;
            if (_frame % Every == 0) ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"frame-{_frame:D5}-{now:F1}s{(_liveAt >= 0 ? "-live" : "")}.png"));
            _frame++;
            if (_liveAt >= 0 && now - _liveAt > After) Application.Quit();
        }
    }
