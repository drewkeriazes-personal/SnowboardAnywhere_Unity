using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Music;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Audio.Tests
{
    /// <summary>
    /// U-77: MusicPlayer plays a music folder: two test tones written at test time (no music in the repo), N to the
    /// next, the stations' jukebox when a playlist has no files, the Music group, and the bus low-pass.
    /// </summary>
    public class MusicPlayerTests
    {
        /// <summary>a 16-bit mono WAV of a sine at `hz` (the app tests' music bundle plays one too)</summary>
        public static void Tone(string path, double hz, double sec, int sr = 22050)
        {
            int n = (int)(sec * sr);
            using var w = new BinaryWriter(File.Create(path));
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(sr); w.Write(sr * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * hz * i / sr) * 0.5 * 32767));
        }

        /// <summary>a file track is in the source, not the silent clip the jukebox plays over</summary>
        public static bool TrackLoaded(MusicPlayer p)
        {
            var clip = p.GetComponent<AudioSource>().clip;
            return clip != null && clip.name != "Jukebox";
        }

        /// <summary>
        /// Ticks the player until its track loads or the time is up, in real time: batchmode frames can outrun a file read.
        /// The caller asserts <see cref="TrackLoaded"/>, since a throw in here would skip the caller's finally.
        /// </summary>
        public static IEnumerator UntilTrackLoads(MusicPlayer p, double seconds = 10)
        {
            var waited = Stopwatch.StartNew();
            // the tick comes before the clock, so a load that landed during one long frame still counts
            for (p.Tick(); !TrackLoaded(p) && waited.Elapsed.TotalSeconds < seconds; p.Tick()) yield return null;
        }

        [Test]
        public void TheLoadWaitIsTimed()
        {
            var go = new GameObject("Music");
            try
            {
                var p = go.AddComponent<MusicPlayer>();
                p.folder = Path.Combine(Path.GetTempPath(), "sba-no-music"); // no such folder: the jukebox, so no track ever loads
                p.Init();

                var wait = UntilTrackLoads(p);
                for (int f = 0; f < 2000; f++) Assert.That(wait.MoveNext(), Is.True, "fast frames do not use the wait up");

                wait = UntilTrackLoads(p, 0.05);
                var clock = Stopwatch.StartNew();
                while (wait.MoveNext()) Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(5), "the wait gives up");
                Assert.That(TrackLoaded(p), Is.False, "and says that nothing loaded");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        static double Rms(float[] a) { double s = 0; foreach (var x in a) s += x * x; return Math.Sqrt(s / a.Length); }

        [UnityTest]
        public IEnumerator PlaysAFolderAndNSkips()
        {
            var dir = Path.Combine(Path.GetTempPath(), "sba-music-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "tones"));
            Tone(Path.Combine(dir, "tones", "a.wav"), 440, 3);
            Tone(Path.Combine(dir, "tones", "b.wav"), 660, 3);
            File.WriteAllText(Path.Combine(dir, "playlist.json"),
                "{ \"playlists\": { \"Test tones\": [ { \"file\": \"tones/a.wav\", \"title\": \"A 440\", \"artist\": \"a sine\" }, \"tones/b.wav\" ] } }");
            var go = new GameObject("Music");
            try
            {
                var p = go.AddComponent<MusicPlayer>();
                p.folder = dir;
                p.Init();
                var src = go.GetComponent<AudioSource>();
                Assert.That(src.outputAudioMixerGroup, Is.SameAs(GameMixer.Group("Music")));
                // TS's default playlist (Lofi hip-hop) has no files here: its jukebox plays
                Assert.That(p.toast, Does.EndWith("(built-in) · Lofi hip-hop"));
                Assert.That(p.builtinPlaying, Is.True);
                var buf = new float[1024 * 2];
                double sum = 0;
                for (int k = 0; k < 120; k++) { p.Fill(buf, 2); sum += Rms(buf); }
                Debug.Log($"[music] jukebox rms {sum / 120:F3} over {120 * 1024 / 48000.0:F1} s");
                Assert.That(sum / 120, Is.GreaterThan(0.005), "the jukebox renders");

                // the playlist plays shuffled: it starts on either tone, N plays the other, and the next lap never
                // opens on the one that closed the last
                const string a = "♫ A 440 by a sine · Test tones", b = "♫ tones/b · Test tones";
                p.Apply(0.5, false, "files", "Test tones");
                string first = p.toast;
                Assert.That(first, Is.EqualTo(a).Or.EqualTo(b));
                yield return UntilTrackLoads(p);
                Assert.That(TrackLoaded(p), Is.True, "the first tone loads");
                Debug.Log($"[music] loaded {src.clip.length:F2} s at {src.clip.frequency} Hz, playing {src.isPlaying}");
                Assert.That(src.clip.length, Is.EqualTo(3).Within(0.01));
                Assert.That(src.clip.frequency, Is.EqualTo(22050));
                Assert.That(p.builtinPlaying, Is.False);

                p.queue.NextTrack(); // what N does
                Assert.That(p.toast, Is.EqualTo(first == a ? b : a));
                yield return UntilTrackLoads(p);
                Assert.That(TrackLoaded(p), Is.True, "the second tone loads");
                Assert.That(src.clip.length, Is.EqualTo(3).Within(0.01), "the second tone, streamed");
                // a streamed clip has no samples to read back (GetData), so the low-pass gets b.wav's tone as written
                var data = new float[3 * 22050];
                for (int i = 0; i < data.Length; i++) data[i] = (float)(Math.Sin(2 * Math.PI * 660 * i / 22050) * 0.5);
                // the jukebox's last notes ring out (as TS's do under a file track), then the bus low-pass at 20 kHz
                // passes the tone and Outrun's 300 Hz takes most of 660 Hz away
                for (int k = 0; k < 100; k++) p.Fill(new float[2048], 2);
                var tone = (float[])data.Clone();
                p.Fill(tone, 1);
                Assert.That(Rms(tone), Is.EqualTo(Rms(data)).Within(0.01));
                p.SetMusicStage(1, 300);
                for (int k = 0; k < 20; k++) { tone = (float[])data.Clone(); p.Fill(tone, 1); }
                Debug.Log($"[music] 660 Hz through the low-pass at 300 Hz: rms {Rms(tone):F3} of {Rms(data):F3}");
                Assert.That(Rms(tone), Is.LessThan(Rms(data) * 0.5));
                p.SetMusicStage(1, MusicBus.OPEN);

                p.queue.NextTrack(); // the playlist loops, reshuffled
                Assert.That(p.toast, Is.EqualTo(first));

                p.Apply(0.5, false, "files", "Metal");
                Assert.That(p.toast, Does.EndWith("(built-in) · Metal"));
                p.Apply(0.5, false, "off", "Metal");
                Assert.That(p.queue.nowPlaying, Is.Null);
                // the volume and mute go to the mixer's MusicVolume, which Unity only takes in Play mode: not checked here
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                Directory.Delete(dir, true);
            }
        }

        /// <summary>
        /// by hand: every audio file in SBA_MUSIC (any depth) loads as the player loads it, and starting it stays a
        /// frame's worth of main thread work; its length, channels and start time go to the log
        /// </summary>
        [UnityTest, Explicit("needs SBA_MUSIC")]
        public IEnumerator EveryFormatLoads()
        {
            var dir = Environment.GetEnvironmentVariable("SBA_MUSIC");
            if (string.IsNullOrEmpty(dir)) Assert.Ignore("set SBA_MUSIC to a folder of audio files");
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                var type = MusicPlayer.AudioTypeOf(f);
                if (type == AudioType.UNKNOWN) continue;
                using var req = MusicPlayer.Request(f, type);
                req.SendWebRequest();
                while (!req.isDone) yield return null;
                var watch = Stopwatch.StartNew();
                var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req);
                double ms = watch.Elapsed.TotalMilliseconds;
                Debug.Log($"[music] {Path.GetFileName(f)}: {type}, {req.result}, {clip?.length:F2} s, {clip?.channels} ch, " +
                          $"{clip?.frequency} Hz, started in {ms:F0} ms");
                Assert.That(clip != null && clip.length > 0, Path.GetFileName(f));
                Assert.That(ms, Is.LessThan(16), $"{Path.GetFileName(f)} starts within a frame");
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }
    }
}
