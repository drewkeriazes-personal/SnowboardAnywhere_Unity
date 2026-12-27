using System.Linq;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Audio;

namespace SnowboardAnywhere.Game.Audio
{
    /// <summary>
    /// U-76: plays the ride sounds (Dsp.RideAudio, the TS GameAudio port). Each Update hands this frame's `sounds` to
    /// RideAudio; the audio thread renders the Synth in OnAudioFilterRead into this AudioSource, which goes to the
    /// GameAudio mixer's SFX group. With no `sounds` set it follows the scene's RideDriver (its rider and tuck; no
    /// lift yet). Add it anywhere: it brings its own AudioSource. The synth is stereo (the forest tail): left and
    /// right go to the first two channels, their mean to the rest, and to a mono output.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class RideSounds : MonoBehaviour
    {
        public RideDriver driver;
        /// <summary>what the sounds read each frame; a lift ride or a test sets its own</summary>
        public IRideSounds sounds;

        RideAudio audio;
        RiderSounds fromDriver;
        float[] left = new float[0], right = new float[0];
        readonly System.Diagnostics.Stopwatch busy = new System.Diagnostics.Stopwatch();
        long busyWindowTicks, busyWindowSamples;
        int sampleRate;
        /// <summary>the Effects volume as set (TS sfxVolume, 0.8 until the settings apply)</summary>
        double _volume = 0.8;
        bool _paused;

        void Awake() => Init();

        /// <summary>build the synth and start the source (Awake; an edit mode test calls it, Awake does not run there)</summary>
        public void Init()
        {
            if (audio != null) return;
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            sampleRate = sr;
            audio = new RideAudio(sr, new Rng(Rng.freshSeed()).next, Takes(), Rng.freshSeed());
            AudioSettings.GetDSPBufferSize(out int dsp, out _);
            Buffers(System.Math.Max(dsp, 1024)); // sized once here, so the audio thread doesn't allocate
            var src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("SFX");
            src.spatialBlend = 0;
            // a silent looping clip keeps the source playing; OnAudioFilterRead writes over it
            src.clip = AudioClip.Create("RideSounds", sr, 1, sr, false);
            src.loop = true;
            src.Play();
        }

        /// <summary>the recordings under Resources/RideSounds, a folder a slot (credited in tools/release/asset-credits.json)</summary>
        public static SoundTakes Takes() =>
            new SoundTakes(folder => Resources.LoadAll<AudioClip>(folder).OrderBy(c => c.name).Select(ForestSounds.Copy));

        /// <summary>
        /// A host steps the sounds (the production ride scene, so they hear a hit before it is cleared); the component stays
        /// enabled, since Unity bypasses <c>OnAudioFilterRead</c> on a disabled one and the ride would go silent.
        /// </summary>
        public bool HostDriven { get; set; }

        /// <summary>the Effects volume 0..1, 0 when muted (TS GameAudio.setVolumes; Session applySettings)</summary>
        public void SetVolume(double sfx, bool mute)
        {
            _volume = mute ? 0 : sfx;
            ApplyLevel();
        }

        /// <summary>behind the pause menu and on the main menu the effects go silent (TS GameAudio.setDuck below 1, pause only)</summary>
        public bool Paused
        {
            get => _paused;
            set
            {
                if (_paused == value) return;
                _paused = value;
                ApplyLevel();
            }
        }

        /// <summary>
        /// A time trial run has started: the lift chime's voice (RideAudio.Chime), a placeholder until Drew picks a start
        /// sample (docs/port-decisions.md register)
        /// </summary>
        public void StartCue() { if (audio == null) Init(); audio.Chime(); }

        /// <summary>a tree near the rider let go of its snow, d m from the listener (RideAudio.TreeUnload)</summary>
        public void TreeUnload(double d, double k, bool bomb) { if (audio == null) Init(); audio.TreeUnload(d, k, bomb); }

        /// <summary>the synth this plays (its one-shot log is how a test hears a cue)</summary>
        public RideAudio Audio => audio;

        void ApplyLevel() => GameMixer.SetGain("SfxVolume", _paused ? 0 : _volume);

        void Update()
        {
            if (!HostDriven) Step(Time.deltaTime);
            if (Time.unscaledTime < nextBusyLog || _busyShare <= 0) return;
            nextBusyLog = Time.unscaledTime + BusyLogSeconds;
            Debug.Log($"[audio] ride sounds {_busyShare * 100:F2} % of a core, forest sound {(audio.Forest ? "on" : "off")}");
            if (audio.synth.Faults > 0) Debug.LogWarning($"[audio] ride sounds not finite in {audio.synth.Faults} render quanta");
        }

        /// <summary>how often the player log gets the ride sounds' busy share (s)</summary>
        const float BusyLogSeconds = 30;
        float nextBusyLog = BusyLogSeconds;

        /// <summary>one frame of the sounds (Update; a test calls it directly)</summary>
        public void Step(double dt)
        {
            if (sounds == null)
            {
                if (driver == null) driver = FindAnyObjectByType<RideDriver>();
                if (driver == null || driver.Session == null) return;
                if (fromDriver?.r != driver.Session.Rider) fromDriver = new RiderSounds(driver.Session.Rider);
                fromDriver.tuck = driver.LastInput?.Tuck ?? false;
            }
            audio.Update(sounds ?? fromDriver, dt);
        }

        /// <summary>one frame with the rider held still: the ride eases to silence (RideAudio.Rest)</summary>
        public void Rest(double dt) => audio.Rest(dt);

        /// <summary>the time trial ghost and the rider passed each other</summary>
        public void GhostPass() { if (audio == null) Init(); audio.GhostPass(); }

        /// <summary>
        /// The loudest block (RMS) the audio thread has written: 0 while the filter is bypassed (the component disabled) or
        /// the audio system is off, so a test can tell real output from a synth that only renders when called.
        /// </summary>
        public float PeakOutputRms => _peakRms;
        volatile float _peakRms;

        /// <summary>the audio thread: the synth's mono out copied to every channel</summary>
        void OnAudioFilterRead(float[] data, int channels)
        {
            Fill(data, channels);
            double sum = 0;
            foreach (var x in data) sum += x * x;
            float rms = data.Length > 0 ? (float)System.Math.Sqrt(sum / data.Length) : 0;
            if (rms > _peakRms) _peakRms = rms;
        }

        /// <summary>
        /// render into an interleaved buffer of `channels`; one caller at a time (the synth's state is not shared across
        /// threads), so a test that calls it disables the component first to keep the audio thread out
        /// </summary>
        public void Fill(float[] data, int channels)
        {
            busy.Restart();
            int n = data.Length / channels;
            if (left.Length < n) Buffers(n); // only a buffer larger than the DSP size Unity reported
            audio.synth.Render(left, right, 0, n);
            for (int i = 0, k = 0; i < n; i++)
            {
                float l = left[i], r = right[i], mid = 0.5f * (l + r);
                if (channels == 1) { data[k++] = mid; continue; }
                data[k++] = l; data[k++] = r;
                for (int c = 2; c < channels; c++) data[k++] = mid;
            }
            busy.Stop();
            Busy(busy.ElapsedTicks, n);
        }

        void Buffers(int n) { left = new float[n]; right = new float[n]; }

        /// <summary>
        /// the share of real time the audio thread spent rendering the ride sounds over the last second of audio (0.01
        /// is 1 % of a core): the forest tail's cost, read with -noforestsound off and on (docs/dev/audio.md)
        /// </summary>
        public float BusyShare => _busyShare;
        volatile float _busyShare;

        void Busy(long ticks, int samples)
        {
            busyWindowTicks += ticks; busyWindowSamples += samples;
            if (busyWindowSamples < sampleRate) return;
            double rendered = (double)busyWindowTicks / System.Diagnostics.Stopwatch.Frequency;
            double heard = (double)busyWindowSamples / sampleRate;
            _busyShare = (float)(rendered / heard);
            busyWindowTicks = busyWindowSamples = 0;
        }
    }

    /// <summary>
    /// The GameAudio mixer (Resources/GameAudio.mixer, built by Game/Audio/Editor/GameMixerBuild): Master with SFX and
    /// Music under it, as TS's master, sfx and music gains, at TS's settings defaults (sfx 0.8, music 0.5). RideSounds
    /// and MusicPlayer set its exposed SfxVolume and MusicVolume (dB) from the volume settings and the pause duck.
    /// </summary>
    public static class GameMixer
    {
        static AudioMixer mixer;
        public static AudioMixer Mixer => mixer != null ? mixer : mixer = Resources.Load<AudioMixer>("GameAudio");

        public static AudioMixerGroup Group(string name)
        {
            var g = Mixer != null ? Mixer.FindMatchingGroups(name) : null;
            return g != null && g.Length > 0 ? g[0] : null;
        }

        /// <summary>
        /// a gain as mixer dB: 20 log10, floored at -80 dB, a group's lowest attenuation (0, negative or NaN too), and
        /// capped at 0 dB, since the sliders stop at 1 and TS clamps its music to 1
        /// </summary>
        public static float Db(float gain) => !(gain > 1e-4f) ? -80 : Mathf.Clamp(20 * Mathf.Log10(gain), -80, 0);

        /// <summary>an exposed volume (SfxVolume, MusicVolume) to a linear gain; Unity takes it in Play mode only</summary>
        public static void SetGain(string param, double gain)
        {
            if (Mixer != null) Mixer.SetFloat(param, Db((float)gain));
        }
    }
}
