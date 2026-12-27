using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// U-76 (FEAT-459): the C# ride sounds against what the TS GameAudio did in Chromium with the same ride
    /// (fixtures/audio/born-free.json, made by tools/audio_parity/). Parameters, not bit-exact audio: the AudioParam
    /// values after every frame, the random draws, the one-shots, and the WebAudio building blocks.
    /// </summary>
    public class AudioParityTests
    {
        static JsonDocument doc;
        static JsonElement Root
        {
            get
            {
                if (doc != null) return doc.RootElement;
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                {
                    var f = Path.Combine(d.FullName, "fixtures", "audio", "born-free.json");
                    if (File.Exists(f)) { doc = JsonDocument.Parse(File.ReadAllText(f)); return doc.RootElement; }
                }
                throw new FileNotFoundException("fixtures/audio/born-free.json");
            }
        }
        static JsonElement Ts => Root.GetProperty("ts");
        static double SampleRate => Ts.GetProperty("sampleRate").GetDouble();

        /// <summary>a recorded frame as the sounds' inputs</summary>
        sealed class Frame : IRideSounds
        {
            public double dt;
            public double speed { get; set; }
            public bool onGround { get; set; }
            public bool onLift { get; set; }
            public bool chairPassed { get; set; }
            public bool tuck { get; set; }
            public double treeThump { get; set; }
            public double listenerCanopy => 0;
            public double edgeAngle { get; set; }
            public double toeSign { get; set; }
            public double hardCarve { get; set; }
            public double lateralG { get; set; }
            public double skid { get; set; }
            public double scrape { get; set; }
            public double landingShock { get; set; }
            public double slopeDeg { get; set; }
            public double airTime { get; set; }
            public double vz { get; set; }
            public double crashed { get; set; }
            public string lastHit { get; set; }
            public SurfaceInfo surface { get; } = new SurfaceInfo();
            public SnowState snow { get; } = new SnowState();
            public bool unstrapped { get; set; }
            public bool onFoot { get; set; }
            public double exertion { get; set; }
            public StrapState strapState { get; set; }
            public SkateState skate { get; set; }
            public double skateUnclip => Tuning.SkateUnclip;
            public Discipline discipline { get; set; }
            public bool pressing { get; set; }
            public double pressBalance { get; set; }
            public double tipping => 0;
            public JibType? grind => null; // TS has no rails

            public Frame(JsonElement e)
            {
                double D(string k) => e.GetProperty(k).GetDouble();
                bool B(string k) => e.GetProperty(k).GetBoolean();
                dt = D("dt"); speed = D("speed"); onGround = B("onGround"); onLift = B("riding"); chairPassed = B("passedTower"); tuck = B("tuck");
                edgeAngle = D("edgeAngle"); toeSign = D("toeSign"); hardCarve = D("hardCarve"); lateralG = D("lateralG"); skid = D("skid"); scrape = D("scrape");
                landingShock = D("landingShock"); slopeDeg = D("slopeDeg"); airTime = D("airTime"); vz = D("vz"); crashed = D("crashed"); lastHit = e.GetProperty("lastHit").GetString();
                unstrapped = B("unstrapped"); onFoot = B("onFoot"); exertion = D("exertion"); pressing = B("pressing"); pressBalance = D("pressBalance");
                strapState = WireText.Parse<StrapState>(e.GetProperty("strapState").GetString());
                skate = WireText.Parse<SkateState>(e.GetProperty("skate").GetString());
                discipline = WireText.Parse<Discipline>(e.GetProperty("discipline").GetString());
                var s = e.GetProperty("surface"); surface.Rock = s.GetProperty("rock").GetDouble(); surface.Scree = s.GetProperty("scree").GetDouble(); surface.Canopy = s.GetProperty("canopy").GetDouble(); surface.Shrub = s.GetProperty("shrub").GetDouble();
                var n = e.GetProperty("snow"); snow.groomed = n.GetProperty("groomed").GetDouble(); snow.powder = n.GetProperty("powder").GetDouble(); snow.slush = n.GetProperty("slush").GetDouble(); snow.chop = n.GetProperty("chop").GetDouble(); snow.ice = n.GetProperty("ice").GetDouble();
            }
        }

        static List<Frame> Frames()
        {
            var l = new List<Frame>();
            foreach (var e in Root.GetProperty("frames").EnumerateArray()) l.Add(new Frame(e));
            return l;
        }

        static readonly FieldInfo RngState = TraceNames.Field(typeof(Rng), "s");

        [Test]
        public void ParamsRngAndOneShotsMatchTsEveryFrame()
        {
            var rng = new Rng(1);
            var audio = new RideAudio(SampleRate, rng.next) { log = new List<Voice>() };
            var frames = Frames();
            var tsParams = Ts.GetProperty("params"); var tsRng = Ts.GetProperty("rng"); var names = Ts.GetProperty("names");
            Assert.That(names.GetArrayLength(), Is.EqualTo(Synth.PARAMS));
            double worst = 0; string worstAt = "";
            for (int f = 0; f < frames.Count; f++)
            {
                audio.Update(frames[f], frames[f].dt);
                Assert.That((uint)RngState.GetValue(rng), Is.EqualTo(tsRng[f].GetUInt32()), $"rng state after frame {f}");
                var row = tsParams[f];
                for (int i = 0; i < Synth.PARAMS; i++)
                {
                    double want = row[i].GetDouble(), got = audio.synth.p[i], err = Math.Abs(got - want) / Math.Max(1e-3, Math.Abs(want));
                    if (err > worst) { worst = err; worstAt = $"{names[i].GetString()} frame {f}: {got} vs {want}"; }
                }
            }
            TestContext.WriteLine($"worst param error {worst:G3} ({worstAt}), {audio.log.Count} one-shots");
            Assert.That(worst, Is.LessThan(1e-5), worstAt);

            var shots = Ts.GetProperty("shots");
            Assert.That(audio.log.Count, Is.EqualTo(shots.GetArrayLength()), "one-shot count");
            for (int i = 0; i < audio.log.Count; i++)
            {
                var v = audio.log[i]; var s = shots[i];
                string what = $"one-shot {i}: {s}";
                Assert.That(v.frame, Is.EqualTo(s[0].GetInt32()), what);
                Assert.That(v.tone ? "tone" : "burst", Is.EqualTo(s[1].GetString()), what);
                Assert.That(v.tone ? v.osc.ToString() : v.filter.ToString(), Is.EqualTo(s[2].GetString()), what);
                Assert.That(v.arg, Is.EqualTo(s[3].GetDouble()).Within(1e-9), what);
                Assert.That(v.dur, Is.EqualTo(s[4].GetDouble()).Within(1e-9), what);
                Assert.That(v.gain, Is.EqualTo(s[5].GetDouble()).Within(1e-9), what);
                if (!v.tone) Assert.That(v.q, Is.EqualTo(s[6].GetDouble()).Within(1e-9), what);
                Assert.That(v.sweep, Is.EqualTo(s[7].GetDouble()).Within(1e-9), what);
            }
        }

        [Test]
        public void BiquadResponsesMatchChromium()
        {
            var bq = Ts.GetProperty("biquad"); var freqs = bq.GetProperty("freqs");
            double worstMag = 0, worstPh = 0;
            foreach (var c in bq.GetProperty("cfg").EnumerateArray())
            {
                var type = Enum.Parse<FilterType>(c.GetProperty("type").GetString());
                double f0 = c.GetProperty("f").GetDouble(), q = c.GetProperty("q").GetDouble();
                for (int i = 0; i < freqs.GetArrayLength(); i++)
                {
                    Biquad.Response(type, f0, q, SampleRate, freqs[i].GetDouble(), out var mag, out var ph);
                    double wm = c.GetProperty("mag")[i].GetDouble(), wp = c.GetProperty("phase")[i].GetDouble();
                    worstMag = Math.Max(worstMag, Math.Abs(mag - wm) / Math.Max(1e-4, wm));
                    double dp = Math.Abs(Math.Atan2(Math.Sin(ph - wp), Math.Cos(ph - wp)));
                    if (wm > 1e-3) worstPh = Math.Max(worstPh, dp);
                }
            }
            TestContext.WriteLine($"worst |H| error {worstMag:G3}, worst phase error {worstPh:G3} rad");
            Assert.That(worstMag, Is.LessThan(1e-3));
            Assert.That(worstPh, Is.LessThan(1e-3));
        }

        [Test]
        public void ExponentialRampMatchesChromium()
        {
            var r = Ts.GetProperty("ramp"); // every 10th sample of 0.6 ramped to 0.001 over 0.05 s
            for (int i = 0; i < r.GetArrayLength(); i++)
            {
                double t = i * 10 / SampleRate, want = r[i].GetDouble();
                Assert.That(WebAudio.ExpRamp(0.6, 0.001, t, 0.05), Is.EqualTo(want).Within(1e-5 + 1e-4 * want), $"sample {i * 10}");
            }
        }

        [Test]
        public void ShaperMatchesChromium()
        {
            var r = Ts.GetProperty("shaper"); var curve = WebAudio.TanhCurve(1.8);
            for (int i = 0; i < r.GetArrayLength(); i++)
            {
                float x = (float)(-1.2 + 2.4 * (i * 10) / 4799.0);
                Assert.That(WebAudio.Shape(curve, x), Is.EqualTo(r[i].GetDouble()).Within(1e-5), $"x {x}");
            }
        }

        [TestCase("sine", 440), TestCase("triangle", 42), TestCase("sawtooth", 55), TestCase("square", 140)]
        public void OscillatorsFollowChromium(string type, double f)
        {
            var want = Ts.GetProperty("osc").GetProperty(type);
            var t = Enum.Parse<OscType>(type);
            double dph = f / SampleRate, ph = 0, err = 0, pow = 0, dot = 0, gotPow = 0;
            for (int i = 0; i < want.GetArrayLength(); i++)
            {
                double w = want[i].GetDouble(), g = WebAudio.Osc(t, ph, dph);
                ph += dph; ph -= Math.Floor(ph);
                err += (g - w) * (g - w); pow += w * w; dot += g * w; gotPow += g * g;
            }
            double corr = dot / Math.Sqrt(pow * gotPow), rms = Math.Sqrt(gotPow / pow);
            TestContext.WriteLine($"{type}: correlation {corr:F4}, level {rms:F3} of Chromium's");
            // Chromium plays band-limited wavetables (Gibbs ripple on the jumps); the shape and the level are what has to match
            Assert.That(corr, Is.GreaterThan(0.99));
            Assert.That(rms, Is.EqualTo(1).Within(0.05));
        }

        /// <summary>
        /// The whole ride rendered offline (the sfx bus at TS's default 0.8), its loudness per 0.25 s against the TS
        /// render's, with the forest (not in TS) off. Same seed, so the same noise: the envelopes should sit together.
        /// With SBA_AUDIO_OUT set, the render
        /// is written there as raw float32 mono for tools/audio_parity/wav.mjs.
        /// </summary>
        [Test]
        public void RenderLoudnessFollowsTs()
        {
            var output = Render();
            var path = Environment.GetEnvironmentVariable("SBA_AUDIO_OUT");
            if (!string.IsNullOrEmpty(path))
            {
                var bytes = new byte[output.Length * 4];
                Buffer.BlockCopy(output, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(path, bytes);
            }
            var rms = Ts.GetProperty("rms");
            int W = (int)(SampleRate / 4), n = Math.Min(rms.GetArrayLength(), output.Length / W);
            double worstDb = 0; int worstAt = 0;
            for (int w = 0; w < n; w++)
            {
                double s = 0;
                for (int k = w * W; k < (w + 1) * W; k++) s += output[k] * output[k];
                double got = Math.Sqrt(s / W), want = rms[w].GetDouble();
                if (want < 1e-3) { Assert.That(got, Is.LessThan(3e-3), $"window {w} should be near silent"); continue; }
                double db = Math.Abs(20 * Math.Log10(got / want));
                if (db > worstDb) { worstDb = db; worstAt = w; }
            }
            TestContext.WriteLine($"worst loudness difference {worstDb:F2} dB at {worstAt * 0.25:F2} s");
            Assert.That(worstDb, Is.LessThan(1.5));
        }

        /// <summary>update at each frame's time, render up to the next: as the TS offline render suspends once a frame</summary>
        static float[] Render()
        {
            var frames = Frames();
            var audio = new RideAudio(SampleRate, new Rng(1).next) { Forest = false };
            int total = (int)Math.Ceiling(SampleRate * (frames.Count / 60.0 + 0.5));
            var output = new float[total];
            var right = new float[total];
            int at = 0;
            for (int f = 0; f <= frames.Count; f++)
            {
                if (f < frames.Count) audio.Update(frames[f], frames[f].dt);
                int next = f + 1 < frames.Count ? Quantize((f + 1) / 60.0) : total;
                audio.synth.Render(output, right, at, next - at);
                at = next;
            }
            for (int i = 0; i < total; i++) output[i] *= 0.8f;
            return output;
        }

        /// <summary>OfflineAudioContext.suspend rounds its time to a render quantum (128 samples)</summary>
        static int Quantize(double t) => (int)Math.Floor(t * SampleRate / 128) * 128;
    }
}
