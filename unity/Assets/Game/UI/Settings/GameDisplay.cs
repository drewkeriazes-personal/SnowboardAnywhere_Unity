using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>how the game sits on the monitor: a window, a borderless one over the whole screen, or the screen taken over</summary>
    public enum WindowMode { Windowed, Borderless, Full }

    /// <summary>a mode and the pixels drawn; a borderless picture smaller than the desktop is stretched over it</summary>
    public readonly struct DisplayState : IEquatable<DisplayState>
    {
        public readonly WindowMode Mode;
        public readonly int Wide, High;

        public DisplayState(WindowMode mode, (int wide, int high) size) { Mode = mode; (Wide, High) = size; }

        public (int wide, int high) Size => (Wide, High);
        public bool Equals(DisplayState o) => Mode == o.Mode && Size == o.Size;
        public override bool Equals(object o) => o is DisplayState d && Equals(d);
        public override int GetHashCode() => (Mode, Wide, High).GetHashCode();
    }

    /// <summary>the game's window as the engine has it (App/UnityWindow.cs); a change shows in <see cref="Now"/> some frames later</summary>
    public interface IGameWindow
    {
        DisplayState Now { get; }
        /// <summary>the monitor's own size</summary>
        (int wide, int high) Desktop { get; }
        /// <summary>the sizes the monitor can show, any order, repeats and all</summary>
        IEnumerable<(int wide, int high)> Sizes { get; }
        /// <summary>the platform has a real full screen (Windows); elsewhere it is the borderless one</summary>
        bool CanTakeOver { get; }
        void Set(DisplayState state);
    }

    /// <summary>
    /// Settings > Graphics > Display: the choices, the change, and the saved choice. It is saved apart from the settings, under
    /// its own key, since it belongs to this PC's monitor; and not left to Unity, which keeps one window state for every
    /// player build on the PC, so a measured run's small window would be the next game's. Full screen changes the monitor
    /// itself, so it goes back by itself unless kept. Plain C#, no UnityEngine.
    /// </summary>
    public sealed class GameDisplay
    {
        public const string Key = "display";
        /// <summary>how long a full screen choice waits to be kept (s)</summary>
        public const double KeepFor = 10;
        /// <summary>the engine shows an asked change within this (s); after it, what the window says stands</summary>
        const double AskedFor = 0.5;
        /// <summary>a window dragged or switched by Alt+Enter is saved once it has held still this long (s)</summary>
        const double Settled = 1;
        /// <summary>the smallest height offered, and the smallest window saved: the menus do not fit under it</summary>
        const int MinHigh = 720, MinSavedHigh = 360;
        static readonly (int, int)[] Usual = { (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160) };

        readonly IGameWindow _window;
        readonly ISaveStore _saves;
        DisplayState _seen, _wanted;
        DisplayState? _asked, _before;
        double _askedAgo, _still;

        /// <summary>no window: the usual choices on a 1080p desktop, for reading the rows without a game</summary>
        public GameDisplay() { }

        /// <summary><paramref name="saves"/> null: nothing is restored or saved (a test, a measured run, a size from the command line)</summary>
        public GameDisplay(IGameWindow window, ISaveStore saves)
        {
            _window = window;
            _saves = saves;
            if (saves == null) return;
            var saved = Read(saves.getItem(Key));
            if (!saved.Equals(window.Now)) Set(saved);
        }

        (int wide, int high) Desktop => _window?.Desktop ?? (1920, 1080);

        /// <summary>what is on the screen, or was just asked for</summary>
        public DisplayState Now => _asked ?? _window?.Now ?? new DisplayState(WindowMode.Borderless, Desktop);

        /// <summary>seconds left to keep a full screen choice; 0 with none waiting</summary>
        public double KeepLeft { get; private set; }

        public IReadOnlyList<WindowMode> Modes => _window == null || _window.CanTakeOver
            ? new[] { WindowMode.Windowed, WindowMode.Borderless, WindowMode.Full }
            : new[] { WindowMode.Windowed, WindowMode.Borderless };

        /// <summary>the monitor's sizes in its own shape or 16:9, small to large, with the desktop's and the one in use</summary>
        public IReadOnlyList<(int wide, int high)> Sizes
        {
            get
            {
                double shape = Shape(Desktop);
                return (_window?.Sizes ?? Usual)
                    .Where(s => s.high >= MinHigh && (Near(Shape(s), shape) || Near(Shape(s), 16 / 9.0)))
                    .Append(Desktop).Append(Now.Size).Distinct().OrderBy(s => s.wide).ThenBy(s => s.high).ToArray();
            }
        }

        static double Shape((int wide, int high) s) => (double)s.wide / s.high;
        static bool Near(double a, double b) => Math.Abs(a - b) < 0.02;
        bool InsideDesktop((int wide, int high) s) => s.wide < Desktop.wide && s.high < Desktop.high;

        /// <summary>another mode: the desktop's size, or for a window the size in use where it fits, else the largest that does</summary>
        public void Pick(WindowMode mode)
        {
            if (mode == Now.Mode) return;
            var size = mode != WindowMode.Windowed ? Desktop
                : InsideDesktop(Now.Size) ? Now.Size
                : Sizes.Where(InsideDesktop).DefaultIfEmpty(Usual[0]).Last();
            Change(new DisplayState(mode, size));
        }

        public void Pick((int wide, int high) size)
        {
            if (size != Now.Size) Change(new DisplayState(Now.Mode, size));
        }

        void Change(DisplayState to)
        {
            if (to.Mode == WindowMode.Full)
            {
                _before ??= Now;
                KeepLeft = KeepFor;
            }
            else DropWait();
            Set(to);
        }

        public void Keep()
        {
            if (_before == null) return;
            DropWait();
            Save(_wanted);
        }

        /// <summary>back to what was there before the full screen choice; nothing with none waiting</summary>
        public void Revert()
        {
            if (!(_before is DisplayState was)) return;
            DropWait();
            Set(was);
        }

        void DropWait() { _before = null; KeepLeft = 0; }

        void Set(DisplayState to)
        {
            _asked = _wanted = to;
            _askedAgo = 0;
            _window?.Set(to);
        }

        /// <summary>once a frame, in real seconds</summary>
        public void Tick(double dt)
        {
            if (_asked != null && (_askedAgo += dt) >= AskedFor) _asked = null;
            if (_before != null && (KeepLeft -= dt) <= 0) Revert();
            _still = Now.Equals(_seen) ? _still + dt : 0;
            _seen = Now;
            // Windows takes full screen back when another app comes in front, and gives a borderless window: not the player's choice
            bool dropped = _wanted.Mode == WindowMode.Full && Now.Mode == WindowMode.Borderless;
            if (_still >= Settled && _still - dt < Settled && _before == null && !dropped) Save(Now);
        }

        void Save(DisplayState s)
        {
            if (_saves == null || s.High < MinSavedHigh) return;
            string text = Write(s);
            if (_saves.getItem(Key) != text) _saves.setItem(Key, text);
        }

        /// <summary>"windowed 1600x900"; the desktop's own size is left out, so a new monitor gets its own</summary>
        string Write(DisplayState s) => WireText.Of(s.Mode) + (s.Size == Desktop ? "" : " " + SizeText(s.Size));

        /// <summary>a saved choice as this monitor can show it; none, or one that makes no sense: borderless at the desktop's size</summary>
        DisplayState Read(string text)
        {
            var words = (text ?? "").Split(' ');
            var mode = words[0] == "" ? WindowMode.Borderless : WireText.ParseOr(words[0], WindowMode.Borderless);
            if (!Modes.Contains(mode)) mode = WindowMode.Borderless;
            var size = words.Length > 1 && TrySize(words[1], out var s) && s.wide <= Desktop.wide && s.high <= Desktop.high ? s : Desktop;
            if (mode == WindowMode.Full && !Sizes.Contains(size)) size = Desktop;
            return new DisplayState(mode, size);
        }

        public static string SizeText((int wide, int high) s) => $"{s.wide}x{s.high}";

        public static bool TrySize(string text, out (int wide, int high) size)
        {
            size = default;
            var p = (text ?? "").Split('x');
            return p.Length == 2 && int.TryParse(p[0], out size.wide) && int.TryParse(p[1], out size.high) && size.wide > 0 && size.high > 0;
        }
    }
}
