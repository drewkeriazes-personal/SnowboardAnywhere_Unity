using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Sim;
using Voice = SnowboardAnywhere.Game.Audio.Music.Voice;

namespace SnowboardAnywhere.Game.Audio.Chase
{
    /// <summary>which roar: TS ChaseAudio's Roar</summary>
    public enum Roar { Spawn, Sight, Angry, GiveUp, Wake }

    /// <summary>what the chase asks of the music (MusicPlayer): TS GameAudio's setMusicStage, scratchStop and resumeMusic</summary>
    public interface IChaseMusic
    {
        /// <summary>a gain 0..1 and a low-pass cutoff (Hz) on the music bus</summary>
        void Stage(double gain, double lowpass);
        /// <summary>caught: a file track winds down and pauses, the jukebox stops dead</summary>
        void ScratchStop();
        /// <summary>after a run: the stage back to full, a paused track playing again, else the music restarted</summary>
        void Resume();
    }

    /// <summary>
    /// The Outrun chase sounds, port of game/src/audio/ChaseAudio.ts, so the chase can be played by ear: the monster's
    /// sounds (gallop thuds that open up as it closes in, roars, breathing under 40 m and snorts under 15 m, a tree
    /// crack) on a bus panned at the nearest monster; a heartbeat from 60 bpm at 300 m to 150 at 20 m, a drone from
    /// 300 m in and the boost's wind on the effects; the music ducked and filtered in four stages with the war drums
    /// (a second jukebox playing the `chase` style) from 150 m in; the countdown, close call, eat, caught and escape
    /// cues. Runs on the main thread; <see cref="ChaseMix"/> renders it. Every random draw is in TS's order.
    /// </summary>
    public sealed class ChaseAudio
    {
        /// <summary>the panner sits this far above the monster's feet (TS setMonster(x, z + 1.5, -y))</summary>
        const double ChestHeight = 1.5;

        readonly Func<double> _random;
        readonly IChaseMusic _music;
        double _breathT, _snortT, _heartT;
        bool _drumsOn;
        int _stage;
        /// <summary>the smoothed distance (m) the stages run on</summary>
        double _d = double.PositiveInfinity;
        double _breathGain, _breathFreq = ChaseMix.BreathFreq, _droneGain, _droneFreq = ChaseMix.DroneFreq;
        double _windGain, _windFreq = ChaseMix.WindFreq;

        /// <summary>every voice call, stage and drums change, as the parity fixture records TS's (null: not kept)</summary>
        public List<object[]> Log;
        /// <summary>every voice queued and whether it went to the monster bus (the parity tests; null: not kept)</summary>
        public List<(Voice voice, bool bus)> Played;

        /// <summary>the audio thread's half: render it into the chase's AudioSource</summary>
        public ChaseMix Mix { get; }

        /// <param name="random">TS's Math.random: the jitters, offsets, snort gaps and drum seeds</param>
        public ChaseAudio(double sampleRate, Func<double> random, IChaseMusic music)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _music = music;
            Mix = new ChaseMix(sampleRate);
        }

        /// <summary>the layers as set by the last update: breath gain and frequency, drone, wind (the parity tests)</summary>
        public double[] Layers => new[] { _breathGain, _breathFreq, _droneGain, _droneFreq, _windGain, _windFreq };

        /// <summary>the listener (the camera) in pack metres, its forward and up directions</summary>
        public void SetListener((double x, double y, double z) at, (double x, double y, double z) forward,
            (double x, double y, double z) up) =>
            Mix.Listen(at, forward, up);

        /// <summary>the nearest monster: the bus pans to it</summary>
        public void SetMonster(MonsterState m) => Mix.Place((m.x, m.y, m.z + ChestHeight));

        /// <summary>
        /// Once a frame: <paramref name="dist"/> the nearest monster's distance (infinite before it spawns),
        /// <paramref name="chasing"/> while the run is on, <paramref name="boosting"/> during the boost.
        /// </summary>
        public void Update(double dt, double dist, bool chasing, bool boosting)
        {
            double k = Math.Min(1, dt * 6);
            double Lerp(double g, double target) => g + (target - g) * k;
            _d = IsFinite(dist) ? (IsFinite(_d) ? _d + (dist - _d) * Math.Min(1, dt * 3) : dist) : double.PositiveInfinity;
            double d = chasing ? _d : double.PositiveInfinity;
            // breathing in and out under 40 m, panting snorts under 15 m
            double near = Clamp01((40 - d) / 25);
            _breathT += dt * (0.5 + 1.5 * near);
            double env = Math.Max(0, Math.Sin(_breathT * Math.PI * 2));
            _breathGain = Lerp(_breathGain, near * (0.25 + 0.5 * env * env));
            _breathFreq = 350 + 400 * env;
            _snortT -= dt;
            if (d < 15 && _snortT <= 0)
            {
                _snortT = 0.5 + _random() * 0.4;
                Burst(true, FilterType.bandpass, 800, 0.12, 0.7, 1.5, 300);
            }
            Heartbeat(dt, d);
            double closing = Math.Max(0, 1 - d / 300);
            _droneGain = Lerp(_droneGain, d < 300 ? 0.05 + 0.05 * closing : 0);
            _droneFreq = 34 + 6 * closing;
            _windGain = Lerp(_windGain, boosting ? 0.45 : 0);
            _windFreq = boosting ? 700 : 400;
            Mix.SetLayers(_breathGain, _breathFreq, _droneGain, _droneFreq, _windGain, _windFreq);
            Stage(d > 300 ? 0 : d > 150 ? 1 : d > 60 ? 2 : 3);
        }

        /// <summary>60 bpm at 300 m up to 150 at 20 m, each beat a thump and a softer one 0.14 s after (TS's setTimeout)</summary>
        void Heartbeat(double dt, double d)
        {
            if (!(d < 300)) { _heartT = 0; return; }
            double bpm = 60 + 90 * Clamp01((300 - d) / 280);
            _heartT += dt * bpm / 60;
            if (_heartT < 1) return;
            _heartT -= 1;
            double g = 0.25 + 0.5 * (1 - Math.Min(1, d / 300));
            Thump(55, 0.1, g);
            Thump(50, 0.09, g * 0.7, 0.14);
        }

        /// <summary>the music stage (0 full, 1 at 0.7, 2 at 0.6 under 800 Hz, 3 silent under 500 Hz); the drums from stage 2</summary>
        void Stage(int stage)
        {
            if (stage == _stage) return;
            _stage = stage;
            if (stage == 0) MusicStage(1, 20000);
            else if (stage == 1) MusicStage(0.7, 20000);
            else if (stage == 2) MusicStage(0.6, 800);
            else MusicStage(0, 500);
            if (stage >= 2 && !_drumsOn)
            {
                _drumsOn = true;
                int seed = (int)Math.Floor(_random() * 1000);
                Log?.Add(new object[] { "drums", seed, "chase" });
                Mix.Drums(seed);
            }
            if (stage < 2 && _drumsOn) StopDrums();
        }

        void MusicStage(double gain, double lowpass)
        {
            Log?.Add(new object[] { "stage", gain, lowpass });
            _music?.Stage(gain, lowpass);
        }

        void StopDrums()
        {
            _drumsOn = false;
            Log?.Add(new object[] { "drumsStop" });
            Mix.Drums(null);
        }

        /// <summary>nothing chasing any more (stopped, eaten, escaped): the layers off; the music is the owner's to restore</summary>
        public void Stop()
        {
            _breathGain = _droneGain = _windGain = 0;
            Mix.SetLayers(_breathGain, _breathFreq, _droneGain, _droneFreq, _windGain, _windFreq);
            if (_drumsOn) StopDrums();
            _stage = 0;
            _d = double.PositiveInfinity;
            _heartT = 0;
        }

        /// <summary>the run is over (TS OutrunMode.end and the retry): the layers off and the music back</summary>
        public void End()
        {
            Stop();
            _music?.Resume();
        }

        /// <summary>an Outrun sim event to its sounds (TS GameAudio.outrunEvent)</summary>
        public void Hear(OutrunEvent e)
        {
            switch (e.kind)
            {
                case OutrunEventKind.wake: Roar(Chase.Roar.Wake); break;
                case OutrunEventKind.spawn: // the first wakes with its own roar
                    if (e.m != null && e.m.id > 1) Roar(Chase.Roar.Spawn);
                    break;
                case OutrunEventKind.roar: Roar(Chase.Roar.Spawn); break;
                case OutrunEventKind.sight: Roar(Chase.Roar.Sight); break;
                case OutrunEventKind.closecall: Roar(Chase.Roar.Angry); CloseCall(); break;
                case OutrunEventKind.footfall: if (e.m != null) Footfall(e.m.dist); break;
                case OutrunEventKind.escaped: Roar(Chase.Roar.GiveUp); End(); Fanfare(); break;
                case OutrunEventKind.caught:
                    if (e.m == null) break;
                    _music?.ScratchStop();
                    Stop();
                    break;
            }
        }

        // ---------------------------------------------------------------- the voices

        /// <summary>
        /// The noise buffer from a random offset (looping back to a random loop start) through a filter at `freq` (+/- 8 %)
        /// gliding to `sweep`, the gain held at `gain` and ramped to 0.001 over `dur`; `at` seconds from now.
        /// </summary>
        void Burst(bool bus, FilterType type, double freq, double dur, double gain, double q = 0.7, double sweep = 0, double at = 0)
        {
            double now = Mix.Time, t = now + at;
            double jitter = _random(), loopStart = _random(), offset = _random();
            Log?.Add(new object[]
            {
                "burst", bus ? "bus" : "sfx", type.ToString(), freq, dur, gain, q, sweep, at, now, new[] { jitter, loopStart, offset },
            });
            var ffreq = new Param(freq).Set(freq * (0.92 + jitter * 0.16), t);
            if (sweep > 0) ffreq.Exp(Math.Max(30, sweep), t + dur);
            var v = new Voice { filter = type, q = q, ffreq = ffreq, gain = new Param(gain).Set(gain, t).Exp(0.001, t + dur) };
            v.srcs.Add(new Src
            {
                noise = true, loop = true, loopStart = loopStart * 1.5, offset = offset * 1.5, start = t, stop = t + dur,
            });
            Queue(v, bus);
        }

        /// <summary>an oscillator at `freq` gliding to `glide`, its gain from `gain` to 0.001 over `dur`; `at` seconds on</summary>
        void Tone(bool bus, double freq, double dur, double gain, OscType type = OscType.sine, double glide = 0, double at = 0)
        {
            double now = Mix.Time, t = now + at;
            Log?.Add(new object[] { "tone", bus ? "bus" : "sfx", freq, dur, gain, type.ToString(), glide, at, now });
            var f = new Param(freq).Set(freq, t);
            if (glide > 0) f.Exp(glide, t + dur);
            var v = new Voice { gain = new Param(gain).Set(gain, t).Exp(0.001, t + dur) };
            v.srcs.Add(new Src { type = type, freq = f, start = t, stop = t + dur });
            Queue(v, bus);
        }

        void Queue(Voice v, bool bus)
        {
            Played?.Add((v, bus));
            Mix.Add(v, bus);
        }

        void Thump(double freq, double dur, double gain, double at = 0) => Tone(false, freq, dur, gain, OscType.sine, freq * 0.6, at);

        /// <summary>a gallop footfall at distance d: a low thud that opens up as it closes in</summary>
        public void Footfall(double d)
        {
            double close = Clamp01((400 - d) / 370);
            Burst(true, FilterType.lowpass, 90 + 310 * close, 0.14, 0.8 + 0.6 * close, 0.8);
            Tone(true, 48, 0.12, 0.5 + 0.4 * close, OscType.sine, 30);
        }

        /// <summary>a sawtooth growl swept through a band-pass with an 11 Hz vibrato, and a noise rasp on top</summary>
        public void Roar(Roar kind)
        {
            double t = Mix.Time;
            double dur = kind == Chase.Roar.Angry ? 0.9 : kind == Chase.Roar.Wake ? 1.6 : 1.3;
            double f0 = kind == Chase.Roar.Angry ? 150 : kind == Chase.Roar.GiveUp ? 110 : 95, f1 = kind == Chase.Roar.Angry ? 90 : 55;
            Log?.Add(new object[] { "roar", kind.ToString().ToLowerInvariant(), t });
            var v = new Voice
            {
                filter = FilterType.bandpass, q = 1.6,
                ffreq = new Param(260).Set(260, t).Exp(600, t + dur * 0.4).Exp(180, t + dur),
                gain = new Param(0.0001).Set(0.0001, t).Exp(0.9, t + 0.08).Set(0.9, t + dur * 0.6).Exp(0.001, t + dur),
            };
            v.srcs.Add(new Src
            {
                type = OscType.sawtooth, freq = new Param(f0 * 0.7).Set(f0 * 0.7, t).Exp(f0, t + 0.12).Exp(f1, t + dur),
                vibHz = 11, vibCents = 18, start = t, stop = t + dur + 0.05,
            });
            Queue(v, true);
            Burst(true, FilterType.bandpass, 900, dur, 0.5, 0.8, 300);
            Burst(true, FilterType.lowpass, 120, dur * 0.8, 0.9);
        }

        /// <summary>a small tree snapping as it bounds through</summary>
        public void Crack()
        {
            Burst(true, FilterType.highpass, 2200, 0.09, 0.6, 0.8);
            Tone(true, 140, 0.07, 0.3, OscType.square, 70);
            Burst(true, FilterType.lowpass, 400, 0.25, 0.4, 0.7, 150, 0.05);
        }

        /// <summary>the boost: a whoosh up front, and the wind layer does the rest</summary>
        public void BoostWhoosh() => Burst(false, FilterType.bandpass, 500, 0.6, 0.6, 0.8, 3000);

        /// <summary>a 3-2-1 beep, or the go</summary>
        public void CountBeep(bool go) => Tone(false, go ? 1320 : 880, go ? 0.5 : 0.15, 0.2, OscType.square);

        /// <summary>a close call: a short rising sting</summary>
        public void CloseCall()
        {
            Tone(false, 600, 0.25, 0.15, OscType.triangle, 1200);
            Tone(false, 900, 0.3, 0.12, OscType.triangle, 1800, 0.12);
        }

        // the eat sequence's cues
        public void Pop()
        {
            Burst(false, FilterType.bandpass, 1400, 0.09, 0.9, 1.2, 500);
            Tone(false, 700, 0.12, 0.3, OscType.square, 250);
        }

        public void Gulp()
        {
            Tone(false, 330, 0.22, 0.35, OscType.sine, 110);
            Burst(false, FilterType.lowpass, 700, 0.18, 0.4, 0.7, 200);
        }

        public void Burp()
        {
            double t = Mix.Time;
            Log?.Add(new object[] { "burp", t });
            var v = new Voice
            {
                filter = FilterType.lowpass, q = 1,
                ffreq = new Param(380).Set(380, t).Lin(180, t + 0.7),
                gain = new Param(0.0001).Set(0.0001, t).Exp(0.7, t + 0.05).Set(0.7, t + 0.45).Exp(0.001, t + 0.75),
            };
            v.srcs.Add(new Src
            {
                type = OscType.sawtooth, freq = new Param(75).Set(75, t).Lin(48, t + 0.7), vibHz = 22, vibCents = 60,
                start = t, stop = t + 0.8,
            });
            Queue(v, false);
            Burst(false, FilterType.lowpass, 300, 0.7, 0.4, 0.7, 120);
        }

        public void Spit()
        {
            Burst(false, FilterType.bandpass, 1100, 0.2, 0.5, 1.0, 2500);
            Tone(false, 500, 0.15, 0.2, OscType.triangle, 900);
        }

        /// <summary>caught: a slide whistle down and a boing</summary>
        public void Sting()
        {
            Tone(false, 1100, 0.7, 0.2, OscType.sine, 180);
            Tone(false, 220, 0.35, 0.2, OscType.square, 330, 0.75);
            Tone(false, 165, 0.5, 0.18, OscType.square, 110, 1.0);
        }

        /// <summary>escaped: a little fanfare</summary>
        public void Fanfare()
        {
            double[] notes = { 660, 880, 1100, 1320 };
            for (int i = 0; i < notes.Length; i++) Tone(false, notes[i], i == 3 ? 0.6 : 0.18, 0.18, OscType.square, 0, i * 0.16);
        }

        static bool IsFinite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static double Clamp01(double x) => Math.Max(0, Math.Min(1, x));
    }
}
