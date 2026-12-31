using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// U-77 (FEAT-460): the C# music against what the TS music did in Node (fixtures/audio/jukebox.json, made by
    /// tools/audio_parity/jukebox_record.mjs): playlist.json parsing, the play queue (Math.random as mulberry32, so
    /// Shuffle all's order matches), the music bus low-pass and gains, and every instrument call of the jukebox score.
    /// </summary>
    public class JukeboxParityTests
    {
        static JsonDocument doc;
        static JsonElement Root
        {
            get
            {
                if (doc != null) return doc.RootElement;
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                {
                    var f = Path.Combine(d.FullName, "fixtures", "audio", "jukebox.json");
                    if (File.Exists(f)) { doc = JsonDocument.Parse(File.ReadAllText(f)); return doc.RootElement; }
                }
                throw new FileNotFoundException("fixtures/audio/jukebox.json");
            }
        }

        static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static List<(string name, List<TrackInfo> tracks)> Parse(JsonElement raw) => Playlists.Parse(GameJson.Parse(raw.GetRawText()));

        [Test]
        public void StationsAreTs()
        {
            var st = Root.GetProperty("stations").EnumerateArray().Select(s => (Str(s, "name"), Str(s, "style"))).ToArray();
            Assert.That(Playlists.STATIONS, Is.EqualTo(st));
            Assert.That(Playlists.SHUFFLE_ALL, Is.EqualTo(Root.GetProperty("shuffleAll").GetString()));
        }

        [Test]
        public void PlaylistJsonParsesAsTs()
        {
            foreach (var c in Root.GetProperty("parse").EnumerateArray())
            {
                var got = Parse(c.GetProperty("raw"));
                var want = c.GetProperty("out").EnumerateArray().ToList();
                Assert.That(got.Select(g => g.name), Is.EqualTo(want.Select(w => Str(w, "name"))), c.GetProperty("raw").GetRawText());
                for (int i = 0; i < want.Count; i++)
                {
                    var wt = want[i].GetProperty("tracks").EnumerateArray().ToList();
                    Assert.That(got[i].tracks.Count, Is.EqualTo(wt.Count));
                    for (int k = 0; k < wt.Count; k++)
                    {
                        var g = got[i].tracks[k];
                        Assert.That(new[] { g.file, g.title, g.artist, g.license, g.url },
                            Is.EqualTo(new[] { "file", "title", "artist", "license", "url" }.Select(f => Str(wt[k], f))), $"{got[i].name} {k}");
                    }
                }
            }
        }

        [Test]
        public void FolderPlaylists()
        {
            var dir = Path.Combine(Path.GetTempPath(), "sba-music-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var f in new[] { "ska/02 b.ogg", "ska/01 a.MP3", "ska/notes.txt", "Road trip/x.wav", "Metal/y.aiff", "empty/readme.md" })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, f)));
                    File.WriteAllText(Path.Combine(dir, f), "");
                }
                var got = Playlists.FromFolder(dir).Select(p => $"{p.name}: {string.Join(", ", p.tracks.Select(t => $"{t.file} ({t.title})"))}");
                Assert.That(got, Is.EqualTo(new[] { "Metal: Metal/y.aiff (Metal/y)", "Road trip: Road trip/x.wav (Road trip/x)", "Ska-punk: ska/01 a.MP3 (ska/01 a), ska/02 b.ogg (ska/02 b)" }));
                // a playlist.json wins over the subfolders
                File.WriteAllText(Path.Combine(dir, "playlist.json"), Root.GetProperty("playlist").GetRawText());
                Assert.That(Playlists.FromFolder(dir).Select(p => p.name), Is.EqualTo(new[] { "Ska-punk", "Metal", "Road trip" }));
                Assert.That(Playlists.FromFolder(Path.Combine(dir, "none")), Is.Empty);
            }
            finally { Directory.Delete(dir, true); }
        }

        /// <summary>records what the queue plays, as the TS recorder's fake &lt;audio&gt; and jukebox did</summary>
        sealed class Out : IMusicOut
        {
            public readonly List<string> played = new List<string>();
            public bool builtinPlaying { get; private set; }
            public void PlayFile(TrackInfo t) { builtinPlaying = false; played.Add("file:" + t.file); }
            public void PlayBuiltin(string style, int seed) { builtinPlaying = true; played.Add($"builtin:{style}:{seed}"); }
            public void Stop() => builtinPlaying = false;
        }

        [Test]
        public void QueueIsTs()
        {
            foreach (var sc in Root.GetProperty("queue").EnumerateArray())
            {
                string name = sc.GetProperty("name").GetString();
                int seed = sc.GetProperty("seed").GetInt32();
                var o = new Out();
                var q = new MusicQueue(o, new Rng(seed).next);
                Assert.That(q.queue.Count, Is.EqualTo(0));
                q.random = new Rng(seed + 1000).next;
                var lists = Parse(sc.GetProperty("json"));
                int step = 0;
                foreach (var s in sc.GetProperty("steps").EnumerateArray())
                {
                    var op = s.GetProperty("op");
                    if (Str(op, "source") is string src) q.source = src;
                    if (Str(op, "playlist") is string pl) q.playlist = pl;
                    switch (Str(op, "op"))
                    {
                        case "load": q.Load(lists); break;
                        case "next": q.NextTrack(); break;
                        case "ended": q.Advance(); break;
                        case "error": q.TrackFailed(); break;
                        case "jukeboxEnded": o.Stop(); q.Advance(); break;
                        case "setPlaylist": q.SetPlaylist(Str(op, "name")); break;
                        case "setSource": q.SetSource(Str(op, "src")); break;
                    }
                    string at = $"{name}, step {step++} ({Str(op, "op")})";
                    var items = q.queue.Select(it => it.track != null ? $"{it.list}|{it.track.file}" : $"{it.list}|{it.style}|{it.seed}");
                    Assert.That(items, Is.EqualTo(s.GetProperty("queue").EnumerateArray().Select(x => x.GetString())), at);
                    Assert.That(q.qi, Is.EqualTo(s.GetProperty("qi").GetInt32()), at);
                    Assert.That(o.played, Is.EqualTo(s.GetProperty("played").EnumerateArray().Select(x => x.GetString())), at);
                    Assert.That(q.nowPlaying, Is.EqualTo(Str(s, "nowPlaying")), at);
                    Assert.That(q.trackName, Is.EqualTo(Str(s, "trackName")), at);
                    o.played.Clear();
                }
                Assert.That(q.playlistNames, Is.EqualTo(sc.GetProperty("playlistNames").EnumerateArray().Select(x => x.GetString())), name);
                Assert.That(q.credits.Select(c => $"{c.list}|{c.track.file}"),
                    Is.EqualTo(sc.GetProperty("credits").EnumerateArray().Select(c => $"{Str(c, "playlist")}|{Str(c, "file")}")), name);
            }
        }

        [Test]
        public void MusicBusIsTs()
        {
            var lp = Root.GetProperty("lowpass");
            Assert.That(lp.GetProperty("type").GetString(), Is.EqualTo("lowpass"));
            Assert.That(MusicBus.OPEN, Is.EqualTo(lp.GetProperty("frequency").GetDouble()));
            Assert.That(MusicBus.Q, Is.EqualTo(lp.GetProperty("Q").GetDouble()));
            var bus = new MusicBus(48000);
            Assert.That(bus.gain, Is.EqualTo(lp.GetProperty("gainAtStart").GetDouble()).Within(1e-12));
            bus.music = 0.3;
            Assert.That(bus.gain, Is.EqualTo(lp.GetProperty("afterVolumes").GetDouble()).Within(1e-12));
            var stage = lp.GetProperty("stage");
            var call = stage.GetProperty("call");
            Assert.That(call[0].GetString(), Is.EqualTo("setTargetAtTime"));
            bus.Stage(0.4, call[1].GetDouble());
            Assert.That(MusicBus.TAU, Is.EqualTo(call[3].GetDouble()));
            Assert.That(bus.target, Is.EqualTo(900));
            Assert.That(bus.gain, Is.EqualTo(stage.GetProperty("gain").GetDouble()).Within(1e-12));
            bus.duck = 0.3;
            Assert.That(bus.gain, Is.EqualTo(lp.GetProperty("ducked").GetDouble()).Within(1e-12));
            // setTargetAtTime: one time constant in, the cutoff has gone 1 - 1/e of the way
            var buf = new float[(int)(48000 * MusicBus.TAU) * 2];
            bus.Process(buf, 2);
            Assert.That(bus.cutoff, Is.EqualTo(900 + (20000 - 900) / Math.E).Within(20000 * 0.002));
            bus.duck = 1; bus.Resume();
            var resume = lp.GetProperty("resume");
            Assert.That(bus.target, Is.EqualTo(resume.GetProperty("call")[1].GetDouble()));
            Assert.That(bus.gain, Is.EqualTo(resume.GetProperty("gain").GetDouble()).Within(1e-12));
        }

        [Test]
        public void ShaperAndOutAreTs()
        {
            var c = Root.GetProperty("comp");
            Assert.That(JukeSynth.OUT_GAIN, Is.EqualTo(c.GetProperty("out").GetDouble()));
            var want = c.GetProperty("shaper").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            var got = new JukeSynth(48000, new Rng(1).next).shaperCurve;
            Assert.That(got.Length, Is.EqualTo(want.Length));
            for (int i = 0; i < want.Length; i++) Assert.That(got[i], Is.EqualTo(want[i]).Within(1e-7));
        }

        static readonly Dictionary<string, object[]> DEFAULTS = new Dictionary<string, object[]> { ["chord"] = new object[] { 0 }, ["leadNote"] = new object[] { false } };

        [Test]
        public void ScoreIsTs()
        {
            foreach (var sc in Root.GetProperty("scores").EnumerateArray())
            {
                string style = sc.GetProperty("style").GetString();
                int seed = sc.GetProperty("seed").GetInt32();
                string at = $"{style} {seed}";
                var synth = new JukeSynth(48000, new Rng(1).next);
                var jb = new Jukebox(synth) { log = new List<object[]>() };
                jb.Play(seed, style);
                Assert.That(jb.trackName, Is.EqualTo(sc.GetProperty("trackName").GetString()), at);
                Assert.That(jb.bpm, Is.EqualTo(sc.GetProperty("bpm").GetInt32()), at);
                Assert.That(jb.root, Is.EqualTo(sc.GetProperty("root").GetInt32()), at);
                Assert.That(jb.prog.Select(p => $"{p.off}{p.q}"), Is.EqualTo(sc.GetProperty("prog").EnumerateArray().Select(p => $"{p[0].GetInt32()}{p[1].GetString()}")), at);
                Assert.That(jb.lead, Is.EqualTo(sc.GetProperty("lead").EnumerateArray().Select(x => x.GetInt32())), at);
                Assert.That(jb.riff, Is.EqualTo(sc.GetProperty("riff").EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Null ? (int?)null : x.GetInt32())), at);
                Assert.That(jb.arp, Is.EqualTo(sc.GetProperty("arp").EnumerateArray().Select(x => x.GetInt32())), at);
                Assert.That(jb.kickPat, Is.EqualTo(sc.GetProperty("kickPat").EnumerateArray().Select(x => x.GetBoolean())), at);

                double max = sc.GetProperty("maxSec").GetDouble();
                while (jb.playing && synth.time < max) { synth.time += 0.08; jb.Schedule(); }
                var ev = sc.GetProperty("events").EnumerateArray().ToList();
                Assert.That(jb.log.Count, Is.EqualTo(ev.Count), at);
                for (int i = 0; i < ev.Count; i++)
                {
                    var w = ev[i].EnumerateArray().ToList();
                    var g = jb.log[i];
                    string ai = $"{at}, event {i}: {ev[i].GetRawText()}";
                    Assert.That(g[0], Is.EqualTo(w[0].GetString()), ai);
                    Assert.That((double)g[1] - 0.1, Is.EqualTo(w[1].GetDouble()).Within(1e-9), ai);
                    for (int k = 2; k < g.Length; k++)
                    {
                        if (k >= w.Count) { Assert.That(g[k], Is.EqualTo(DEFAULTS[(string)g[0]][k - w.Count]), ai); continue; }
                        var x = w[k];
                        if (x.ValueKind == JsonValueKind.Array) Assert.That($"{((ValueTuple<int, string>)g[k]).Item1}{((ValueTuple<int, string>)g[k]).Item2}", Is.EqualTo($"{x[0].GetInt32()}{x[1].GetString()}"), ai);
                        else if (x.ValueKind == JsonValueKind.Number) Assert.That(Convert.ToDouble(g[k]), Is.EqualTo(x.GetDouble()).Within(1e-9), ai);
                        else if (x.ValueKind == JsonValueKind.String) Assert.That(g[k], Is.EqualTo(x.GetString()), ai);
                        else Assert.That(g[k], Is.EqualTo(x.GetBoolean()), ai);
                    }
                }
                // the breath after the last bar (TS endTimer) before the next track
                if (sc.GetProperty("ended").ValueKind == JsonValueKind.Number)
                {
                    Assert.That(jb.playing, Is.False, at);
                    double ended = sc.GetProperty("ended").GetDouble() / 1000;
                    synth.time += ended - 1e-6;
                    Assert.That(jb.TakeEnded(), Is.False, at);
                    synth.time += 2e-6;
                    Assert.That(jb.TakeEnded(), Is.True, at);
                }
            }
        }

        [Test]
        public void EveryStyleRendersSound()
        {
            foreach (var style in new[] { "ska", "house", "metal", "hiphop", "chase" })
            {
                var synth = new JukeSynth(48000, new Rng(3).next);
                var jb = new Jukebox(synth);
                jb.Play(42, style);
                var buf = new float[48000 * 8];
                for (int off = 0; off < buf.Length; off += 1024) { jb.Schedule(); synth.Render(buf, off, Math.Min(1024, buf.Length - off)); }
                double sum = 0, peak = 0;
                foreach (var x in buf) { Assert.That(float.IsFinite(x), style); sum += x * x; peak = Math.Max(peak, Math.Abs(x)); }
                double rms = Math.Sqrt(sum / buf.Length);
                TestContext.WriteLine($"{style}: rms {rms:F3}, peak {peak:F3}");
                Assert.That(rms, Is.InRange(0.02, 0.5), style);
                Assert.That(peak, Is.LessThan(1.5), style);
            }
        }

        /// <summary>
        /// The C# side of tools/audio_parity/jukebox_render.mjs: the same four styles and seeds, 10 s each, the score
        /// scheduled every 0.08 s, to raw float32 mono at 48 kHz in SBA_JUKEBOX_RENDER.
        /// </summary>
        [Test, Explicit("writes a render for listening")]
        public void RenderForEars()
        {
            var path = Environment.GetEnvironmentVariable("SBA_JUKEBOX_RENDER");
            Assert.That(path, Is.Not.Null.And.Not.Empty, "set SBA_JUKEBOX_RENDER to the output .f32");
            const int SR = 48000, STEP = SR * 8 / 100;
            using var w = new BinaryWriter(File.Create(path));
            foreach (var (style, seed) in new[] { ("ska", 11), ("house", 12), ("metal", 13), ("hiphop", 14) })
            {
                var synth = new JukeSynth(SR, new Rng(3).next);
                var jb = new Jukebox(synth);
                jb.Play(seed, style);
                var buf = new float[STEP];
                for (int done = 0; done < SR * 10; done += STEP)
                {
                    int n = Math.Min(STEP, SR * 10 - done);
                    synth.Render(buf, 0, n);
                    for (int i = 0; i < n; i++) w.Write(buf[i]);
                    jb.Schedule();
                }
            }
        }
    }
}
