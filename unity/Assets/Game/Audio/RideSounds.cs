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
    /// lift yet). Add it anywhere: it brings its own AudioSource.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class RideSounds : MonoBehaviour
    {
        public RideDriver driver;
        /// <summary>what the sounds read each frame; a lift ride or a test sets its own</summary>
        public IRideSounds sounds;

        RideAudio audio;
        RiderSounds fromDriver;
        float[] mono = new float[0];

        void Awake() => Init();

        /// <summary>build the synth and start the source (Awake; an edit mode test calls it, Awake does not run there)</summary>
        public void Init()
        {
            if (audio != null) return;
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            audio = new RideAudio(sr, new Rng(Rng.freshSeed()).next);
            var src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("SFX");
            src.spatialBlend = 0;
            // a silent looping clip keeps the source playing; OnAudioFilterRead writes over it
            src.clip = AudioClip.Create("RideSounds", sr, 1, sr, false);
            src.loop = true;
            src.Play();
        }

        void Update() => Step(Time.deltaTime);

        /// <summary>one frame of the sounds (Update; a test calls it directly)</summary>
        public void Step(double dt)
        {
            if (sounds == null)
            {
                if (driver == null) driver = FindAnyObjectByType<RideDriver>();
                if (driver == null || driver.Session == null) return;
                if (fromDriver?.r != driver.Session.Rider) fromDriver = new RiderSounds(driver.Session.Rider);
                fromDriver.tuck = driver.LastInput?.tuck ?? false;
            }
            audio.Update(sounds ?? fromDriver, dt);
        }

        /// <summary>the audio thread: the synth's mono out copied to every channel</summary>
        void OnAudioFilterRead(float[] data, int channels) => Fill(data, channels);

        public void Fill(float[] data, int channels)
        {
            int n = data.Length / channels;
            if (mono.Length < n) mono = new float[n];
            audio.synth.Render(mono, 0, n);
            for (int i = 0, k = 0; i < n; i++)
                for (int c = 0; c < channels; c++) data[k++] = mono[i];
        }
    }

    /// <summary>
    /// The GameAudio mixer (Resources/GameAudio.mixer, built by Game/Audio/Editor/GameMixerBuild): Master with SFX and
    /// Music under it, as TS's master, sfx and music gains, at TS's settings defaults (sfx 0.8, music 0.5). The
    /// volume settings and the pause duck (TS setVolumes, setDuck) set its exposed SfxVolume and MusicVolume (dB) when they are ported.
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

        /// <summary>a gain as mixer dB (the mixer's floor is -80 dB)</summary>
        public static float Db(float gain) => gain <= 1e-4f ? -80 : Mathf.Max(-80, 20 * Mathf.Log10(gain));
    }
}
