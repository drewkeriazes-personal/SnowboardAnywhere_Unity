using System;
using System.Globalization;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The App's command line (a player or the Editor). `-menuStill &lt;png&gt; [-menuStillAt &lt;s&gt;]` saves the screen once the
    /// menu (or the first-run screen) has been up that long, then quits; `-menuPicker` opens Change resort once the menu is
    /// live; `-mapStill &lt;dir&gt;` saves the map and the mountain view; `-hudStill` and `-uiStill` are
    /// <see cref="HudStill"/> and <see cref="UiStill"/>; `-outrunSeed n` fixes every Outrun run's seed; `-inputView` turns
    /// the input display on whatever the setting says.
    /// </summary>
    sealed class AppArgs
    {
        public ScreenStill MenuStill { get; }
        public bool MenuPicker { get; }
        public string MapStillDir { get; }
        public HudStill HudStill { get; }
        public UiStill UiStill { get; }
        public uint? OutrunSeed { get; }
        public bool InputView { get; }
        /// <summary>a still that compares against TS at a device pixel ratio of 1</summary>
        public bool AnyStill => MenuStill != null || MapStillDir != null || HudStill != null || UiStill != null;

        public AppArgs(string[] args, float menuStillAt)
        {
            string Value(string name)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            if (Value("-menuStill") is string still)
                MenuStill = new ScreenStill(still, Value("-menuStillAt") is string at ? float.Parse(at, CultureInfo.InvariantCulture) : menuStillAt);
            MenuPicker = Array.IndexOf(args, "-menuPicker") >= 0;
            MapStillDir = Value("-mapStill");
            if (Value("-outrunSeed") is string seed) OutrunSeed = uint.Parse(seed, CultureInfo.InvariantCulture);
            HudStill = HudStill.FromArgs(args);
            UiStill = UiStill.FromArgs(args);
            InputView = Array.IndexOf(args, "-inputView") >= 0;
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
