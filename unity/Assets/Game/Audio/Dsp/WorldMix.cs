using System;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// <see cref="WorldSound"/> on the audio thread: every sound is placed again each render quantum, from an ear that glides
    /// between the frames, so riding past something never steps its level or its side.
    /// </summary>
    sealed class WorldMix
    {
        const int Quantum = 128;
        /// <summary>s: the ease of the ear, the volume and a steady sound's place and level; the fade of a steady sound, and of all hits</summary>
        const double Ease = 0.03, Fade = 0.15;
        /// <summary>m on the map within which a sound draws to the middle, so passing under one never flips it across</summary>
        const double Beside = 10;
        /// <summary>Butterworth, in WebAudio's dB</summary>
        const float Q = -3.01f;
        /// <summary>the volume eases to 0 and never gets there: below this it is off</summary>
        const double Off = 1e-5;

        readonly object _gate = new object();
        readonly double _rate;
        readonly SteadyVoice[] _steady;
        readonly HitVoice[] _hits;
        readonly WorldSource[] _wanted = new WorldSource[WorldSound.Voices];
        readonly float[] _left = new float[Quantum], _right = new float[Quantum];
        Ear _earTo, _ear;
        double _volumeTo, _volume, _hitsUp = 1;
        bool _resting;
        /// <summary>the reader last begun for each slot whose takes are read whole: the next voice goes on from there</summary>
        readonly GrainReader[] _latest = new GrainReader[WorldTakes.Steady];
        volatile int _faults;

        public WorldMix(double sampleRate, WorldTakes takes, uint seed)
        {
            _rate = sampleRate;
            var random = new Rng(seed);
            _steady = Enumerable.Range(0, WorldSound.Voices).Select(_ => new SteadyVoice(takes, sampleRate, random)).ToArray();
            _hits = Enumerable.Range(0, WorldSound.Hits).Select(_ => new HitVoice()).ToArray();
        }

        public int Faults => _faults;

        public void Set(in Ear ear, WorldSource[] steady, double volume, bool resting)
        {
            lock (_gate)
            {
                _earTo = ear;
                _volumeTo = volume;
                _resting = resting;
                Array.Copy(steady, _wanted, steady.Length);
            }
        }

        /// <summary>a hit in <paramref name="delay"/> s, unless every hit voice is busy</summary>
        public void Play(in WorldSource hit, Take take, double delay)
        {
            lock (_gate) Array.Find(_hits, h => h.Free)?.Begin(hit, take, delay * _rate, take.Rate / _rate);
        }

        public void Render(float[] left, float[] right, int count)
        {
            lock (_gate)
                for (int at = 0; at < count; at += Quantum) RenderQuantum(left, right, at, Math.Min(Quantum, count - at));
        }

        void RenderQuantum(float[] left, float[] right, int at, int n)
        {
            double k = 1 - Math.Exp(-n / (Ease * _rate));
            _ear = _ear.Toward(_earTo, k);
            _volume += (_volumeTo - _volume) * k;
            if (_volumeTo <= 0 && _volume < Off) { Stop(); return; }
            Array.Clear(_left, 0, n);
            Array.Clear(_right, 0, n);
            for (int v = 0; v < _steady.Length; v++) _steady[v].Add(this, _wanted[v], k, n);
            double hitsWere = _hitsUp, step = n / (Fade * _rate);
            _hitsUp = _resting ? Math.Max(0, _hitsUp - step) : Math.Min(1, _hitsUp + step);
            foreach (var hit in _hits)
                if (hitsWere + _hitsUp > 0) hit.Add(this, n);
                else hit.Stop();
            float sum = 0;
            for (int i = 0; i < n; i++) sum += Math.Abs(_left[i]) + Math.Abs(_right[i]);
            if (float.IsNaN(sum) || float.IsInfinity(sum)) { _faults++; Stop(); return; }
            for (int i = 0; i < n; i++) { left[at + i] += _left[i]; right[at + i] += _right[i]; }
        }

        void Stop()
        {
            foreach (var voice in _steady) voice.Clear();
            foreach (var hit in _hits) hit.Stop();
        }

        /// <summary>a sound's gain on each side and its lowpass corner, from the ear as it is this quantum</summary>
        (double left, double right, float corner) Place(V3 at, WorldSlot slot)
        {
            var from = at - _ear.At;
            double metres = from.Length, gain = WorldTakes.CarryOf(slot).Gain(metres) * _volume;
            var (left, right) = _ear.Pan(at, Math.Min(1, Geom2D.Length(from.x, from.y) / Beside));
            return (left * gain, right * gain, (float)Carry.Corner(metres));
        }

        /// <summary>one steady sound at a time: it fades out before the voice goes to another</summary>
        sealed class SteadyVoice
        {
            readonly GrainReader[] _readers;
            readonly SnowBand.Filter[] _bands;
            readonly double _rate;
            WorldSource _now;
            V3 _at;
            double _level, _fade, _wasLeft, _wasRight;

            public SteadyVoice(WorldTakes takes, double rate, Rng random)
            {
                _rate = rate;
                var slots = Enumerable.Range(0, WorldTakes.Steady).Select(i => (WorldSlot)i).ToArray();
                _readers = slots.Select(s => takes.Of(s).Length > 0
                    ? new GrainReader(takes.Of(s), rate, random, WorldTakes.IsWhole(s)) : null).ToArray();
                _bands = slots.Select(s => new SnowBand.Filter(SnowBand.Of(s))).ToArray();
            }

            public void Add(WorldMix mix, in WorldSource wanted, double k, int n)
            {
                if (_fade <= 0)
                {
                    if (wanted.Level <= 0) return;
                    (_now, _at, _level) = (wanted, wanted.At, wanted.Level);
                    Clear();
                    GoOn(mix, _now.Slot);
                }
                bool on = wanted.Same(_now);
                if (on) _now = wanted;
                double step = n / (Fade * _rate);
                _fade = on ? Math.Min(1, _fade + step) : Math.Max(0, _fade - step);
                _at = _at.Toward(_now.At, k);
                _level += (_now.Level - _level) * k;
                var reader = _readers[(int)_now.Slot];
                if (reader == null) return;
                var band = _bands[(int)_now.Slot];
                var (left, right, corner) = mix.Place(_at, _now.Slot);
                left *= _level * _fade;
                right *= _level * _fade;
                band.Set(corner, _rate);
                for (int i = 0; i < n; i++)
                {
                    double u = (i + 1.0) / n;
                    float x = band.Next(reader.Next(_now.Pitch));
                    mix._left[i] += (float)(x * (_wasLeft + (left - _wasLeft) * u));
                    mix._right[i] += (float)(x * (_wasRight + (right - _wasRight) * u));
                }
                (_wasLeft, _wasRight) = (left, right);
            }

            void GoOn(WorldMix mix, WorldSlot slot)
            {
                var reader = _readers[(int)slot];
                if (reader == null || !WorldTakes.IsWhole(slot)) return;
                if (mix._latest[(int)slot] != null) reader.Resume(mix._latest[(int)slot]);
                mix._latest[(int)slot] = reader;
            }

            /// <summary>back to silence</summary>
            public void Clear()
            {
                _fade = _wasLeft = _wasRight = 0;
                foreach (var band in _bands) band.Clear();
            }
        }

        /// <summary>one hit, free again once its take is over</summary>
        sealed class HitVoice
        {
            readonly Biquad _dull = new Biquad(FilterType.lowpass);
            WorldSource _source;
            Take _take;
            double _wait, _pos, _step, _wasLeft, _wasRight;
            bool _started;

            public bool Free => _take == null;

            public void Begin(in WorldSource source, Take take, double wait, double step)
            {
                (_source, _take, _wait, _step) = (source, take, wait, step * source.Pitch);
                _pos = 0;
                _started = false;
                _dull.Clear();
            }

            public void Stop() => _take = null;

            public void Add(WorldMix mix, int n)
            {
                if (_take == null) return;
                if (_wait >= n) { _wait -= n; return; }
                var (left, right, corner) = mix.Place(_source.At, _source.Slot);
                left *= _source.Level * mix._hitsUp;
                right *= _source.Level * mix._hitsUp;
                if (!_started) (_wasLeft, _wasRight, _started) = (left, right, true); // its front is the sound: no ramp in
                _dull.Set(corner, Q, mix._rate);
                for (int i = (int)_wait; i < n; i++)
                {
                    if (_pos >= _take.Samples.Length) { _take = null; return; }
                    double u = (i + 1.0) / n;
                    float x = _dull.Process(_take.Read(_pos));
                    mix._left[i] += (float)(x * (_wasLeft + (left - _wasLeft) * u));
                    mix._right[i] += (float)(x * (_wasRight + (right - _wasRight) * u));
                    _pos += _step;
                }
                _wait = 0;
                (_wasLeft, _wasRight) = (left, right);
            }
        }
    }
}
