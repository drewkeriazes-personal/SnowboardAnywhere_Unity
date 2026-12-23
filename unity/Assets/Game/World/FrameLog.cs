using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// Where the main thread's time went, frame by frame. The player loop's parts follow one another (<see cref="Phase"/>),
    /// the game's systems nest inside them (<see cref="Enter"/>, <see cref="Leave"/>), and each moment counts for the
    /// innermost one, so a frame's parts add up to the frame. Beside the wall time it keeps the time the thread was
    /// running: a part that is long but hardly ran was waiting, or the PC had given the core to another program.
    /// </summary>
    public sealed class FrameLog
    {
        /// <summary>frames and parts kept in a window; later ones are not recorded</summary>
        const int MaxFrames = 8192, MaxParts = 256;

        readonly Func<long> _wallClock, _runClock;
        readonly double _wallPerMs, _runPerMs;
        readonly List<string> _names = new List<string>();
        readonly Dictionary<string, int> _index = new Dictionary<string, int>();
        readonly int[] _open = new int[64];
        readonly float[][] _wall = new float[MaxFrames][], _run = new float[MaxFrames][];
        int _depth, _frames;
        bool _inFrame;
        long _lastWall, _lastRun;

        /// <param name="wallClock">time now, <paramref name="wallPerMs"/> to the ms</param>
        /// <param name="runClock">the time this thread has run, <paramref name="runPerMs"/> to the ms (0: not measured)</param>
        /// <param name="reserveFrames">frames made room for ahead, so recording them makes no garbage</param>
        public FrameLog(Func<long> wallClock, double wallPerMs, Func<long> runClock, double runPerMs, int reserveFrames = 0)
        {
            (_wallClock, _wallPerMs, _runClock, _runPerMs) = (wallClock, wallPerMs, runClock, runPerMs);
            for (int i = 0; i < Math.Min(reserveFrames, MaxFrames); i++) Room(i);
        }

        /// <summary>whole frames recorded since <see cref="Clear"/></summary>
        public int Frames => Math.Max(0, _inFrame ? _frames - 1 : _frames);
        public bool RunMeasured => _runPerMs > 0;
        public IReadOnlyList<string> Names => _names;

        /// <summary>drops what was recorded; recording starts with the next <see cref="Frame"/></summary>
        public void Clear()
        {
            for (int i = 0; i < _frames; i++) { Array.Clear(_wall[i], 0, MaxParts); Array.Clear(_run[i], 0, MaxParts); }
            _frames = _depth = 0;
            _inFrame = false;
        }

        /// <summary>a frame starts, in the part <paramref name="phase"/>; the one before it is whole</summary>
        public void Frame(string phase)
        {
            Charge();
            _inFrame = _frames < MaxFrames;
            if (_inFrame) Room(_frames++);
            Phase(phase);
        }

        /// <summary>the player loop's next part; ends the one before it, and any system a throw left open</summary>
        public void Phase(string name)
        {
            Charge();
            _open[0] = Index(name);
            _depth = 1;
        }

        public void Enter(string name)
        {
            Charge();
            if (_depth < _open.Length) _open[_depth] = Index(name);
            _depth++;
        }

        public void Leave()
        {
            Charge();
            if (_depth > 1) _depth--;
        }

        /// <summary>ms of <paramref name="part"/> (an index into <see cref="Names"/>) in frame <paramref name="frame"/></summary>
        public (double wall, double run) At(int frame, int part) => (_wall[frame][part], _run[frame][part]);

        void Charge()
        {
            long wall = _wallClock(), run = _runPerMs > 0 ? _runClock() : 0;
            if (_inFrame && _depth > 0)
            {
                int part = _open[Math.Min(_depth, _open.Length) - 1];
                _wall[_frames - 1][part] += (float)((wall - _lastWall) / _wallPerMs);
                if (_runPerMs > 0) _run[_frames - 1][part] += (float)((run - _lastRun) / _runPerMs);
            }
            (_lastWall, _lastRun) = (wall, run);
        }

        void Room(int frame)
        {
            _wall[frame] ??= new float[MaxParts];
            _run[frame] ??= new float[MaxParts];
        }

        int Index(string name)
        {
            if (_index.TryGetValue(name, out int i)) return i;
            if (_names.Count == MaxParts) return MaxParts - 1; // the last part takes what has no room
            _names.Add(name);
            return _index[name] = _names.Count - 1;
        }
    }
}
