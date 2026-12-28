using System.Linq;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio
{
    /// <summary>
    /// Plays the sounds that have a place on the mountain (<see cref="WorldSound"/>, whose volume is the ambience setting),
    /// rendered in OnAudioFilterRead into this stereo AudioSource on the mixer's SFX group, so the effects volume, mute and the
    /// pause's silence apply as to the ride sounds. The ride scene drives <see cref="Sound"/>.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class WorldSounds : MonoBehaviour
    {
        /// <summary>how often the player log gets the busy share (s)</summary>
        const float LogSeconds = 30;

        float[] _left = new float[0], _right = new float[0];
        float _nextLog = LogSeconds;
        BusyMeter _busy;

        /// <summary>null until <see cref="Init"/></summary>
        public WorldSound Sound { get; private set; }

        /// <summary>the recordings under Resources/WorldSounds, a folder a slot (credited in tools/release/asset-credits.json)</summary>
        public static WorldTakes Takes() =>
            new WorldTakes(folder => Resources.LoadAll<AudioClip>(folder).OrderBy(c => c.name).Select(ForestSounds.Copy));

        void Awake() => Init();

        /// <summary>build the sounds and start the source (Awake; an edit mode test calls it, Awake does not run there)</summary>
        public void Init()
        {
            if (Sound != null) return;
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            _busy = new BusyMeter(sr);
            Sound = new WorldSound(sr, Takes(), Rng.freshSeed());
            var src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("SFX");
            src.spatialBlend = 0; // the mix pans each sound itself
            // a silent looping clip keeps the source playing; OnAudioFilterRead writes over it
            src.clip = AudioClip.Create("WorldSounds", sr, 1, sr, false);
            src.loop = true;
            src.Play();
        }

        void Update()
        {
            if (Time.unscaledTime < _nextLog || _busy.Share <= 0) return;
            _nextLog = Time.unscaledTime + LogSeconds;
            Debug.Log($"[audio] world sounds {_busy.Share * 100:F2} % of a core");
            if (Sound.Faults > 0) Debug.LogWarning($"[audio] world sounds not finite in {Sound.Faults} render quanta");
        }

        void OnAudioFilterRead(float[] data, int channels) => Fill(data, channels);

        /// <summary>the audio thread: left and right on the first two channels, their mean on a mono output, any others silent</summary>
        public void Fill(float[] data, int channels)
        {
            System.Array.Clear(data, 0, data.Length);
            if (Sound == null || channels < 1) return;
            _busy.Begin();
            int n = data.Length / channels;
            if (_left.Length < n) { _left = new float[n]; _right = new float[n]; }
            System.Array.Clear(_left, 0, n);
            System.Array.Clear(_right, 0, n);
            Sound.Render(_left, _right, n);
            for (int i = 0, k = 0; i < n; i++, k += channels)
            {
                if (channels == 1) { data[k] = 0.5f * (_left[i] + _right[i]); continue; }
                data[k] = _left[i];
                data[k + 1] = _right[i];
            }
            _busy.End(n);
        }
    }
}
