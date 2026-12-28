using System.Diagnostics;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// What share of real time the audio thread spends rendering one source (0.01 is 1 % of a core), over each second of audio
    /// </summary>
    public sealed class BusyMeter
    {
        readonly Stopwatch _watch = new Stopwatch();
        readonly int _sampleRate;
        long _ticks, _samples;
        volatile float _share;

        public BusyMeter(int sampleRate) { _sampleRate = sampleRate; }

        /// <summary>0 until a second has been rendered</summary>
        public float Share => _share;

        public void Begin() => _watch.Restart();

        public void End(int samples)
        {
            _watch.Stop();
            _ticks += _watch.ElapsedTicks;
            _samples += samples;
            if (_samples < _sampleRate) return;
            _share = (float)((double)_ticks / Stopwatch.Frequency / ((double)_samples / _sampleRate));
            _ticks = _samples = 0;
        }
    }
}
