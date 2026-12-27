using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio
{
    /// <summary>
    /// The forest's own sounds (the <see cref="BoughCreaks"/> and the <see cref="WindBed"/>'s ear wind and bough sough), rendered
    /// in OnAudioFilterRead into this stereo AudioSource on the mixer's SFX group, so the effects volume, mute and the pause's
    /// silence apply as to the ride sounds. The ride scene steps it once a frame with the stand, the wind and the snow load.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class ForestSounds : MonoBehaviour
    {
        /// <summary>the recordings under Resources/ForestWind (CC0, credited in tools/release/asset-credits.json)</summary>
        public const string EarClip = "ForestWind/ear-wind", SoughClip = "ForestWind/bough-sough";

        float[] _left = new float[0], _right = new float[0];

        /// <summary>the creaks (null until <see cref="Init"/>)</summary>
        public BoughCreaks Creaks { get; private set; }

        /// <summary>the ear wind and the sough (null until <see cref="Init"/>)</summary>
        public WindBed Wind { get; private set; }

        void Awake() => Init();

        /// <summary>build the sounds and start the source (Awake; an edit mode test calls it, Awake does not run there)</summary>
        public void Init(uint? seed = null) => Init(seed, Load(EarClip), Load(SoughClip));

        /// <summary>build the sounds on these recordings; a missing one leaves its voice silent</summary>
        public void Init(uint? seed, WindClip ear, WindClip sough)
        {
            if (Creaks != null) return;
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            uint s = seed ?? Rng.freshSeed();
            Creaks = new BoughCreaks(sr, s);
            Wind = new WindBed(sr, ear, sough, s);
            var src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("SFX");
            src.spatialBlend = 0; // the creaks pan themselves
            // a silent looping clip keeps the source playing; OnAudioFilterRead writes over it
            src.clip = AudioClip.Create("ForestSounds", sr, 1, sr, false);
            src.loop = true;
            src.Play();
        }

        /// <summary>
        /// one frame: <paramref name="stand"/> 0 open .. 1 closed at the listener, the wind over the canopy (m/s), its swell
        /// 0..1 and the snow on the boughs 0..1
        /// </summary>
        public void Step(double dt, double stand, double windSpeed, double gust, double load)
        {
            if (Creaks == null) return;
            Creaks.Update(dt, stand, windSpeed, gust);
            Wind.Set(ForestMix.Of(stand, windSpeed, load));
        }

        static WindClip Load(string name) => Copy(Resources.Load<AudioClip>(name));

        /// <summary>
        /// a clip's samples, copied here on the main thread so the audio thread never touches the AudioClip; an empty clip
        /// when it is missing or its data will not load
        /// </summary>
        internal static WindClip Copy(AudioClip clip)
        {
            if (clip == null || (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData())) return default;
            var data = new float[clip.samples * clip.channels];
            var samples = clip.GetData(data, 0) ? new WindClip(data, clip.channels, clip.frequency) : default;
            Resources.UnloadAsset(clip); // the bed keeps its own copy
            return samples;
        }

        void OnAudioFilterRead(float[] data, int channels) => Fill(data, channels);

        /// <summary>the audio thread: left and right on the first two channels, their sum on a mono output, any others silent</summary>
        public void Fill(float[] data, int channels)
        {
            System.Array.Clear(data, 0, data.Length);
            if (Creaks == null || channels < 1) return;
            int n = data.Length / channels;
            if (_left.Length < n) { _left = new float[n]; _right = new float[n]; }
            System.Array.Clear(_left, 0, n);
            System.Array.Clear(_right, 0, n);
            Creaks.Render(_left, _right, n);
            Wind.Render(_left, _right, n);
            for (int i = 0, k = 0; i < n; i++, k += channels)
            {
                if (channels == 1) { data[k] = _left[i] + _right[i]; continue; }
                data[k] = _left[i];
                data[k + 1] = _right[i];
            }
        }
    }
}
