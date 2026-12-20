using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio
{
    /// <summary>
    /// Plays the Outrun chase sounds (<see cref="ChaseAudio"/>): its mix rendered in OnAudioFilterRead into this stereo
    /// AudioSource on the mixer's SFX group, so the effects volume, mute and the pause's silence apply as to the ride
    /// sounds. The modes drive <see cref="Audio"/>; the ride scene sets the listener from the camera each frame.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class ChaseSounds : MonoBehaviour
    {
        /// <summary>the chase's sounds (null until <see cref="Init"/>)</summary>
        public ChaseAudio Audio { get; private set; }

        /// <summary>build the sounds over `music` and start the source (the ride scene, or an edit mode test)</summary>
        public void Init(IChaseMusic music)
        {
            if (Audio != null) return;
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            Audio = new ChaseAudio(sr, new Rng(Rng.freshSeed()).next, music);
            var src = GetComponent<AudioSource>();
            src.outputAudioMixerGroup = GameMixer.Group("SFX");
            src.spatialBlend = 0; // the mix pans the monster itself
            // a silent looping clip keeps the source playing; OnAudioFilterRead writes over it
            src.clip = AudioClip.Create("ChaseSounds", sr, 1, sr, false);
            src.loop = true;
            src.Play();
        }

        /// <summary>the listener: a camera's position and its forward and up, in pack metres</summary>
        public void Listen((double x, double y, double z) at, (double x, double y, double z) forward, (double x, double y, double z) up) =>
            Audio?.SetListener(at, forward, up);

        void OnAudioFilterRead(float[] data, int channels) => Audio?.Mix.Render(data, channels);
    }
}
