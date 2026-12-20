using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Sim;
using Voice = SnowboardAnywhere.Game.Audio.Music.Voice;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The Outrun chase sounds against what TS's ChaseAudio did in Node (fixtures/audio/chase.json, made by
    /// tools/audio_parity/chase_record.mjs): the graph's constants, a scripted 42 s chase frame by frame (the layers,
    /// every voice call with its random draws, the music stages and the war drums), and each voice shape's automation.
    /// </summary>
    public class ChaseParityTests
    {
        const int SR = 48000;
        static JsonDocument doc;
        static JsonElement Root
        {
            get
            {
                if (doc != null) return doc.RootElement;
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                {
                    var f = Path.Combine(d.FullName, "fixtures", "audio", "chase.json");
                    if (File.Exists(f)) { doc = JsonDocument.Parse(File.ReadAllText(f)); return doc.RootElement; }
                }
                throw new FileNotFoundException("fixtures/audio/chase.json");
            }
        }

        sealed class Music : IChaseMusic
        {
            public readonly List<string> calls = new List<string>();
            public void Stage(double gain, double lowpass) => calls.Add($"stage {gain} {lowpass}");
            public void ScratchStop() => calls.Add("scratch");
            public void Resume() => calls.Add("resume");
        }

        [Test]
        public void GraphIsTs()
        {
            var g = Root.GetProperty("graph");
            var p = g.GetProperty("panner");
            Assert.That(p.GetProperty("distanceModel").GetString(), Is.EqualTo("inverse"));
            Assert.That(ChasePanner.RefDistance, Is.EqualTo(p.GetProperty("refDistance").GetDouble()));
            Assert.That(ChasePanner.Rolloff, Is.EqualTo(p.GetProperty("rolloffFactor").GetDouble()));
            void Layer(string name, string type, double f, double q)
            {
                var l = g.GetProperty(name);
                Assert.That((l.GetProperty("type").GetString(), l.GetProperty("frequency").GetDouble(), l.GetProperty("Q").GetDouble()),
                    Is.EqualTo((type, f, q)), name);
            }
            Layer("breath", "bandpass", ChaseMix.BreathFreq, ChaseMix.BreathQ);
            Layer("wind", "lowpass", ChaseMix.WindFreq, ChaseMix.WindQ);
            var drone = g.GetProperty("drone");
            Assert.That(drone.GetProperty("type").GetString(), Is.EqualTo("sawtooth"));
            Assert.That(drone.GetProperty("frequency").GetDouble(), Is.EqualTo(ChaseMix.DroneFreq));
            var df = drone.GetProperty("filter");
            Assert.That((df.GetProperty("type").GetString(), df.GetProperty("frequency").GetDouble(), df.GetProperty("Q").GetDouble()),
                Is.EqualTo(("lowpass", ChaseMix.DroneCut, ChaseMix.DroneQ)));
            Assert.That(ChaseMix.DrumsVolume, Is.EqualTo(g.GetProperty("drumsVolume").GetDouble()));
        }

        static void Call(ChaseAudio c, JsonElement call)
        {
            string name = call[0].GetString();
            switch (name)
            {
                case "countBeep": c.CountBeep(call[1].GetBoolean()); break;
                case "roar":
                    c.Roar(Enum.GetValues(typeof(Roar)).Cast<Roar>().Single(r => r.ToString().ToLowerInvariant() == call[1].GetString()));
                    break;
                case "boostWhoosh": c.BoostWhoosh(); break;
                case "closeCall": c.CloseCall(); break;
                case "crack": c.Crack(); break;
                case "stop": c.Stop(); break;
                case "pop": c.Pop(); break;
                case "gulp": c.Gulp(); break;
                case "burp": c.Burp(); break;
                case "spit": c.Spit(); break;
                case "sting": c.Sting(); break;
                case "fanfare": c.Fanfare(); break;
                case "footfall": c.Footfall(call[1].GetDouble()); break;
                default: Assert.Fail($"unknown call {name}"); break;
            }
        }

        static void Same(JsonElement want, object got, string at)
        {
            switch (want.ValueKind)
            {
                case JsonValueKind.String: Assert.That(got, Is.EqualTo(want.GetString()), at); break;
                case JsonValueKind.Number: Assert.That(Convert.ToDouble(got), Is.EqualTo(want.GetDouble()).Within(1e-9), at); break;
                case JsonValueKind.Array:
                    var list = ((System.Collections.IEnumerable)got).Cast<object>().ToList();
                    Assert.That(list.Count, Is.EqualTo(want.GetArrayLength()), at);
                    for (int i = 0; i < list.Count; i++) Same(want[i], list[i], $"{at}[{i}]");
                    break;
                default: Assert.Fail($"{at}: {want.ValueKind}"); break;
            }
        }

        [Test]
        public void TheChaseIsTs()
        {
            double dt = Root.GetProperty("dt").GetDouble();
            var music = new Music();
            var c = new ChaseAudio(SR, new Rng(2).next, music) { Log = new List<object[]>() };
            long rendered = 0;
            var buf = new float[4096];
            int k = 0, entries = 0;
            foreach (var f in Root.GetProperty("frames").EnumerateArray())
            {
                // the audio clock at this frame's time, as TS's currentTime
                long due = (long)Math.Round(k * dt * SR);
                while (rendered < due)
                {
                    int n = (int)Math.Min(buf.Length / 2, due - rendered);
                    c.Mix.Render(new float[n * 2], 2);
                    rendered += n;
                }
                var d = f.GetProperty("dist");
                double dist = d.ValueKind == JsonValueKind.Null ? double.PositiveInfinity : d.GetDouble();
                c.Log.Clear();
                foreach (var call in f.GetProperty("calls").EnumerateArray()) Call(c, call);
                c.Update(dt, dist, f.GetProperty("chasing").GetBoolean(), f.GetProperty("boosting").GetBoolean());
                string at = $"frame {k}";
                var layers = f.GetProperty("layers").EnumerateArray().Select(x => x.GetDouble()).ToArray();
                Assert.That(c.Layers, Is.EqualTo(layers).Within(1e-9), $"{at}: breath, drone and wind");
                var log = f.GetProperty("log");
                Assert.That(c.Log.Count, Is.EqualTo(log.GetArrayLength()), $"{at}: the voices, stages and drums");
                // TS plays the heartbeat's second thump from a setTimeout; here it is a tone queued that much later
                double later = f.GetProperty("later").GetArrayLength() > 0 ? f.GetProperty("later")[0].GetDouble() / 1000 : 0;
                for (int i = 0; i < c.Log.Count; i++)
                {
                    var want = log[i];
                    var got = c.Log[i];
                    bool secondThump = later > 0 && want[0].GetString() == "tone" && want[2].GetDouble() == 50;
                    Assert.That(got.Length, Is.EqualTo(want.GetArrayLength()), $"{at}: {want}");
                    for (int j = 0; j < got.Length; j++)
                    {
                        if (secondThump && j == 7) { Assert.That(got[j], Is.EqualTo(later), $"{at}: the second thump's delay"); continue; }
                        Same(want[j], got[j], $"{at}: {want[0].GetString()} [{j}]");
                    }
                }
                entries += c.Log.Count;
                k++;
            }
            Assert.That(entries, Is.GreaterThan(250));
            Assert.That(music.calls, Does.Contain("stage 0 500"));
        }

        /// <summary>a param's automation against TS's calls: the value at each event and halfway along each ramp</summary>
        static double shift;

        static void Automation(Param p, JsonElement calls, string at)
        {
            double pt = double.NaN, pv = double.NaN;
            int i = 0;
            foreach (var call in calls.EnumerateArray())
            {
                string kind = call[0].GetString();
                double v = call[1].GetDouble(), t = call[2].GetDouble() + shift;
                if (i++ > 0 && kind != "setValueAtTime")
                {
                    double mid = (pt + t) / 2, want = kind == "linearRampToValueAtTime" ? (pv + v) / 2 : Math.Sqrt(pv * v);
                    Assert.That(p.At(mid), Is.EqualTo(want).Within(Math.Abs(want) * 1e-6), $"{at}: halfway to {t}");
                }
                Assert.That(p.At(t), Is.EqualTo(v).Within(Math.Abs(v) * 1e-9), $"{at}: {kind} at {t}");
                pt = t; pv = v;
            }
        }

        [Test]
        public void EachVoiceShapeIsTs()
        {
            foreach (var shape in Root.GetProperty("shapes").EnumerateObject())
            {
                var c = new ChaseAudio(SR, new Rng(3).next, null) { Played = new List<(Voice, bool)>() };
                c.Mix.Render(new float[(int)(10.0 * SR) * 2], 2);
                Assert.That(c.Mix.Time, Is.EqualTo(10).Within(1e-6));
                shift = c.Mix.Time - 10; // the clock adds 16-sample blocks, so it sits a hair off TS's exact 10
                string name = shape.Name;
                if (name.StartsWith("roar ")) Call(c, JsonDocument.Parse($"[\"roar\", \"{name.Substring(5)}\"]").RootElement);
                else Call(c, JsonDocument.Parse($"[\"{name}\"]").RootElement);
                var nodes = shape.Value.EnumerateArray().ToList();
                int n = 0;
                foreach (var (v, _) in c.Played)
                {
                    string at = $"{name}, voice {c.Played.FindIndex(x => x.voice == v)}";
                    var src = v.srcs.Single();
                    if (src.noise)
                    {
                        var (filter, gain, buf) = (nodes[n], nodes[n + 1], nodes[n + 2]); n += 3;
                        Filter(v, filter, at);
                        Automation(v.gain, gain.GetProperty("gain").GetProperty("calls"), at + " gain");
                        Assert.That(buf.GetProperty("kind").GetString(), Is.EqualTo("src"), at);
                        Assert.That(src.start - shift, Is.EqualTo(buf.GetProperty("start")[0].GetDouble()).Within(1e-9), at + " start");
                        Assert.That(src.offset, Is.EqualTo(buf.GetProperty("start")[1].GetDouble()).Within(1e-12), at + " offset");
                        Assert.That(src.stop - shift, Is.EqualTo(buf.GetProperty("stop")[0].GetDouble()).Within(1e-9), at + " stop");
                        Assert.That(src.loop && buf.GetProperty("loop").GetBoolean(), at + " loop");
                        Assert.That(src.loopStart, Is.EqualTo(buf.GetProperty("loopStart").GetDouble()).Within(1e-12), at + " loop start");
                    }
                    else if (v.filter.HasValue)
                    {
                        var (osc, vib, vibGain, filter, gain) = (nodes[n], nodes[n + 1], nodes[n + 2], nodes[n + 3], nodes[n + 4]); n += 5;
                        Osc(src, osc, at);
                        Assert.That(src.vibHz, Is.EqualTo(vib.GetProperty("frequency").GetProperty("value").GetDouble()),
                            at + " vibrato rate");
                        Assert.That(src.vibCents, Is.EqualTo(vibGain.GetProperty("gain").GetProperty("value").GetDouble()),
                            at + " vibrato depth");
                        Filter(v, filter, at);
                        Automation(v.gain, gain.GetProperty("gain").GetProperty("calls"), at + " gain");
                    }
                    else
                    {
                        var (osc, gain) = (nodes[n], nodes[n + 1]); n += 2;
                        Osc(src, osc, at);
                        Automation(v.gain, gain.GetProperty("gain").GetProperty("calls"), at + " gain");
                    }
                }
                Assert.That(n, Is.EqualTo(nodes.Count), $"{name}: every TS node has its voice");
            }
        }

        static void Filter(Voice v, JsonElement f, string at)
        {
            Assert.That(f.GetProperty("kind").GetString(), Is.EqualTo("filter"), at);
            Assert.That(v.filter.ToString(), Is.EqualTo(f.GetProperty("type").GetString()), at + " filter");
            Assert.That(v.q, Is.EqualTo(f.GetProperty("Q").GetProperty("value").GetDouble()).Within(1e-12), at + " Q");
            Automation(v.ffreq, f.GetProperty("frequency").GetProperty("calls"), at + " filter frequency");
        }

        static void Osc(Src s, JsonElement o, string at)
        {
            Assert.That(o.GetProperty("kind").GetString(), Is.EqualTo("osc"), at);
            var type = o.GetProperty("type");
            Assert.That(s.type.ToString(), Is.EqualTo(type.ValueKind == JsonValueKind.Null ? "sine" : type.GetString()), at + " wave");
            Assert.That(s.start - shift, Is.EqualTo(o.GetProperty("start")[0].GetDouble()).Within(1e-9), at + " start");
            Assert.That(s.stop - shift, Is.EqualTo(o.GetProperty("stop")[0].GetDouble()).Within(1e-9), at + " stop");
            Automation(s.freq, o.GetProperty("frequency").GetProperty("calls"), at + " frequency");
        }
    }
}
