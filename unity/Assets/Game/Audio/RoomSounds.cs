using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio
{
    /// <summary>
    /// Plays the gear room's sounds (<see cref="RoomMix"/>), rendered in OnAudioFilterRead. On the mixer's Master and not
    /// its SFX group: SFX is silent behind the pause menu, which the room opens from, and the ride's own effects stay
    /// silent there while you are inside. So the effects volume and mute come in through <see cref="RoomMix.Level"/>.
    /// It lives on the room and goes with it.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class RoomSounds : MonoBehaviour
    {
        float[] _left = new float[0], _right = new float[0];

        public RoomMix Mix { get; private set; }

        void Awake()
        {
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            Mix = new RoomMix(sr, Rng.freshSeed());
            var src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("Master");
            src.spatialBlend = 0; // the mix pans the stove and the window itself
            // a silent looping clip keeps the source playing; OnAudioFilterRead writes over it
            src.clip = AudioClip.Create("RoomSounds", sr, 1, sr, false);
            src.loop = true;
            src.Play();
        }

        void OnDestroy() => Destroy(GetComponent<AudioSource>().clip);

        void OnAudioFilterRead(float[] data, int channels)
        {
            System.Array.Clear(data, 0, data.Length);
            if (Mix == null || channels < 1) return;
            int n = data.Length / channels;
            if (_left.Length < n) { _left = new float[n]; _right = new float[n]; }
            System.Array.Clear(_left, 0, n);
            System.Array.Clear(_right, 0, n);
            Mix.Render(_left, _right, n);
            for (int i = 0, k = 0; i < n; i++, k += channels)
            {
                if (channels == 1) { data[k] = 0.5f * (_left[i] + _right[i]); continue; }
                data[k] = _left[i];
                data[k + 1] = _right[i];
            }
        }
    }
}
