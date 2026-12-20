using System;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Sim;
using Voice = SnowboardAnywhere.Game.Audio.Music.Voice;

namespace SnowboardAnywhere.Game.Audio.Chase
{
    /// <summary>
    /// The chase's sound graph (TS ChaseAudio's nodes) rendered on the audio thread: the monster bus (breathing and the
    /// monster's voices) through a <see cref="ChasePanner"/> at the nearest monster, heard from the camera; the effects
    /// (the drone, the boost wind, the heartbeat and cues) and the war drums straight to both ears. The breath and wind
    /// read one 2 s noise buffer as TS's layers read GameAudio's; the voices are <see cref="JukeSynth"/> voices. The
    /// main thread (<see cref="ChaseAudio"/>) and <see cref="Render"/> share it under one lock.
    /// </summary>
    public sealed class ChaseMix
    {
        public const double BreathFreq = 500, BreathQ = 0.9, WindFreq = 500, WindQ = 0.6, DroneFreq = 36, DroneCut = 120, DroneQ = 1;
        /// <summary>TS's war drums play at this out gain</summary>
        public const double DrumsVolume = 0.5;
        /// <summary>the positions' setTargetAtTime time constants (s): the listener's and the monster's</summary>
        const double ListenerTau = 0.02, MonsterTau = 0.05;
        /// <summary>WebAudio's render quantum: the k-rate params and the pan are read once per quantum</summary>
        const int Quantum = 128;

        readonly object _gate = new object();
        readonly double _sampleRate;
        readonly JukeSynth _bus, _sfx, _drumSynth;
        readonly Jukebox _drums;
        readonly float[] _noise;
        readonly Biquad _breath = new Biquad(FilterType.bandpass);
        readonly Biquad _wind = new Biquad(FilterType.lowpass), _drone = new Biquad(FilterType.lowpass);
        double _breathGain, _breathFreq = BreathFreq, _droneGain, _droneFreq = DroneFreq, _windGain, _windFreq = WindFreq;
        double _dronePh;
        int _noisePos;
        V3 _listener, _forward = new V3(0, 1, 0), _up = new V3(0, 0, 1), _monster;
        V3 _listenerTo, _forwardTo = new V3(0, 1, 0), _upTo = new V3(0, 0, 1), _monsterTo;
        double _left = Math.Sqrt(0.5), _right = Math.Sqrt(0.5);
        float[] _busOut = new float[0], _sfxOut = new float[0], _drumsOut = new float[0];

        public ChaseMix(double sampleRate)
        {
            _sampleRate = sampleRate;
            // the noise is the graph's own (TS reads GameAudio's buffer), so it draws nothing from the chase's random
            Func<double> noise = new Rng(0x0c4a5e).next;
            _noise = new float[(int)(sampleRate * 2)];
            for (int i = 0; i < _noise.Length; i++) _noise[i] = (float)(noise() * 2 - 1);
            _bus = new JukeSynth(sampleRate, noise, compress: false, noiseSeconds: 2) { volume = 1 };
            _sfx = new JukeSynth(sampleRate, noise, compress: false, noiseSeconds: 2) { volume = 1 };
            _drumSynth = new JukeSynth(sampleRate, noise) { volume = DrumsVolume };
            _drums = new Jukebox(_drumSynth);
        }

        /// <summary>the audio clock (s): when a voice queued now starts</summary>
        public double Time { get { lock (_gate) return _sfx.time; } }

        /// <summary>the war drums are playing (the tests)</summary>
        public bool DrumsPlaying { get { lock (_gate) return _drums.playing; } }

        /// <summary>the pan as last rendered: each ear's gain with the distance in (the tests)</summary>
        public (double left, double right) Pan { get { lock (_gate) return (_left, _right); } }

        internal void Add(Voice v, bool bus)
        {
            lock (_gate) (bus ? _bus : _sfx).Add(v);
        }

        internal void SetLayers(double breathGain, double breathFreq, double droneGain, double droneFreq, double windGain, double windFreq)
        {
            lock (_gate)
            {
                _breathGain = breathGain; _breathFreq = breathFreq;
                _droneGain = droneGain; _droneFreq = droneFreq;
                _windGain = windGain; _windFreq = windFreq;
            }
        }

        /// <summary>the war drums from this seed, or stopped (null)</summary>
        internal void Drums(int? seed)
        {
            lock (_gate)
            {
                if (seed.HasValue) _drums.Play(seed.Value, "chase");
                else _drums.Stop();
            }
        }

        internal void Listen((double x, double y, double z) at, (double x, double y, double z) forward, (double x, double y, double z) up)
        {
            lock (_gate)
            {
                _listenerTo = new V3(at); _forwardTo = new V3(forward); _upTo = new V3(up);
            }
        }

        internal void Place((double x, double y, double z) at)
        {
            lock (_gate) _monsterTo = new V3(at);
        }

        /// <summary>the audio thread: interleaved `channels` (left on even, right on odd; one channel gets the sum)</summary>
        public void Render(float[] data, int channels)
        {
            int n = data.Length / channels;
            lock (_gate)
            {
                if (_sfxOut.Length < n) { _busOut = new float[n]; _sfxOut = new float[n]; _drumsOut = new float[n]; }
                _drums.Schedule();
                _drumSynth.Render(_drumsOut, 0, n);
                _bus.Render(_busOut, 0, n);
                _sfx.Render(_sfxOut, 0, n);
                for (int at = 0; at < n; at += Quantum) RenderQuantum(data, channels, at, Math.Min(Quantum, n - at));
            }
        }

        void RenderQuantum(float[] data, int channels, int at, int n)
        {
            double secs = n / _sampleRate;
            Ease(ref _listener, _listenerTo, secs, ListenerTau); Ease(ref _forward, _forwardTo, secs, ListenerTau);
            Ease(ref _up, _upTo, secs, ListenerTau); Ease(ref _monster, _monsterTo, secs, MonsterTau);
            double l0 = _left, r0 = _right;
            (_left, _right) = ChasePanner.Gains(_listener, _forward, _up, _monster);
            _breath.Set((float)_breathFreq, (float)BreathQ, _sampleRate);
            _wind.Set((float)_windFreq, (float)WindQ, _sampleRate);
            _drone.Set((float)DroneCut, (float)DroneQ, _sampleRate);
            double dPh = _droneFreq / _sampleRate;
            for (int s = 0; s < n; s++)
            {
                float x = _noise[_noisePos];
                if (++_noisePos >= _noise.Length) _noisePos = 0;
                int i = at + s;
                float bus = _busOut[i] + (float)(_breath.Process(x) * _breathGain);
                float fx = _sfxOut[i] + _drumsOut[i] + (float)(_wind.Process(x) * _windGain)
                    + (float)(_drone.Process(WebAudio.Osc(OscType.sawtooth, _dronePh, dPh)) * _droneGain);
                _dronePh += dPh; if (_dronePh >= 1) _dronePh -= 1;
                double u = (s + 1.0) / n; // the pan glides across the quantum, so a moving monster never zips
                float left = fx + (float)(bus * (l0 + (_left - l0) * u)), right = fx + (float)(bus * (r0 + (_right - r0) * u));
                for (int c = 0; c < channels; c++)
                    data[i * channels + c] = channels == 1 ? (left + right) / 2 : (c & 1) == 0 ? left : right;
            }
        }

        /// <summary>setTargetAtTime over `secs`: 1 - e^(-secs / tau) of the way</summary>
        static void Ease(ref V3 v, V3 to, double secs, double tau)
        {
            double k = 1 - Math.Exp(-secs / tau);
            v = new V3(v.x + (to.x - v.x) * k, v.y + (to.y - v.y) * k, v.z + (to.z - v.z) * k);
        }
    }
}
