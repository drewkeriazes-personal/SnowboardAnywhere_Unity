using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Chase;
using UnityEngine;
using UnityEngine.TestTools;

namespace SnowboardAnywhere.Game.Audio.Tests
{
    /// <summary>
    /// Outrun's hold on the music (TS scratchStop and resumeMusic through <see cref="IChaseMusic"/>): caught stops it where
    /// it is, a held track is never taken for over, N or a new playlist plays on at full speed, and the run's end brings
    /// it back. The chase sounds play on the SFX group.
    /// </summary>
    public class ChaseMusicTests
    {
        [UnityTest]
        public IEnumerator CaughtHoldsTheMusicUntilTheRunEnds()
        {
            var dir = Path.Combine(Path.GetTempPath(), "sba-chase-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            MusicPlayerTests.Tone(Path.Combine(dir, "a.wav"), 440, 1);
            MusicPlayerTests.Tone(Path.Combine(dir, "b.wav"), 660, 1);
            File.WriteAllText(Path.Combine(dir, "playlist.json"), "{ \"playlists\": { \"Tones\": [ \"a.wav\", \"b.wav\" ] } }");
            var go = new GameObject("Music");
            try
            {
                var p = go.AddComponent<MusicPlayer>();
                p.folder = dir;
                p.Init();
                IChaseMusic music = p;

                // a jukebox station: caught stops it dead, and the run's end starts the music again
                Assert.That(p.builtinPlaying, Is.True, "Lofi hip-hop has no files here: its jukebox plays");
                music.ScratchStop();
                Assert.That(p.builtinPlaying, Is.False, "the jukebox stops dead");
                for (int i = 0; i < 5; i++) p.Tick();
                Assert.That(p.builtinPlaying, Is.False, "and stays stopped, the queue not moved on");
                music.Resume();
                Assert.That(p.builtinPlaying, Is.True, "the run over: the music again");

                // a file track caught while it loads waits unstarted, and is not taken for finished
                p.Apply(0.5, false, "files", "Tones");
                string first = p.toast;
                int qi = p.queue.qi;
                music.ScratchStop();
                Assert.That(p.Held, Is.True);
                var src = go.GetComponent<AudioSource>();
                for (int f = 0; f < 600 && (src.clip == null || src.clip.name == "Jukebox"); f++) { p.Tick(); yield return null; }
                Assert.That(src.clip, Is.Not.Null, "the track loads");
                for (int f = 0; f < 30; f++) { p.Tick(); yield return null; }
                Assert.That(src.isPlaying, Is.False, "held: not started");
                Assert.That((p.queue.qi, p.toast), Is.EqualTo((qi, first)), "a held track is not over");
                music.Resume();
                Assert.That(p.Held, Is.False);
                Assert.That(src.pitch, Is.EqualTo(1));

                // N while held plays the next track at its own speed
                music.ScratchStop();
                p.queue.NextTrack();
                Assert.That(p.Held, Is.False, "N lets go of the hold");
                Assert.That(src.pitch, Is.EqualTo(1));
                Assert.That(p.toast, Is.Not.EqualTo(first));

                // with the music off, the run's end leaves it off
                p.Apply(0.5, false, "off", "Tones");
                music.Resume();
                Assert.That(p.queue.nowPlaying, Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void TheChasePlaysOnTheEffects()
        {
            var go = new GameObject("Chase");
            try
            {
                var c = go.AddComponent<ChaseSounds>();
                c.Init(null);
                var src = go.GetComponent<AudioSource>();
                Assert.That(src.outputAudioMixerGroup, Is.SameAs(GameMixer.Group("SFX")), "the effects volume, mute and pause apply");
                Assert.That(src.spatialBlend, Is.EqualTo(0), "the mix pans the monster itself");
                c.Listen((0, 0, 10), (0, 1, 0), (0, 0, 1));
                c.Audio.SetMonster(new Sim.MonsterState { x = -30, z = 8.5 });
                c.Audio.Mix.Render(new float[9600 * 2], 2);
                c.Audio.Roar(Roar.Angry);
                var buf = new float[24000 * 2];
                c.Audio.Mix.Render(buf, 2);
                double l = 0, r = 0;
                for (int i = 0; i < buf.Length; i += 2) { l += buf[i] * buf[i]; r += buf[i + 1] * buf[i + 1]; }
                Assert.That(l, Is.GreaterThan(r * 20), "heard from the left");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
