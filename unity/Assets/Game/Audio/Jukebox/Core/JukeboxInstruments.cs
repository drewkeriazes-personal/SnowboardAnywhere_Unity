using System;
using SnowboardAnywhere.Game.Audio.Dsp;

namespace SnowboardAnywhere.Game.Audio.Music
{
    /// <summary>The jukebox's instruments (TS Jukebox.ts, "instruments"), each a voice or two on the JukeSynth.</summary>
    public sealed partial class Jukebox
    {
        static double Midi(double n) => 440 * Math.Pow(2, (n - 69) / 12);

        static Src Osc(OscType type, double hz, double start, double stop, double detune = 0) =>
            new Src { type = type, freq = new Param(hz), start = start, stop = stop, detune = detune };

        void Log(params object[] call) => log?.Add(call);

        void Kick(double t, string kind)
        {
            Log("kick", t, kind);
            var (f0, f1, dec, gain) = kind == "house" ? (140, 42, 0.32, 1.0) : kind == "metal" ? (190, 55, 0.09, 0.75) : kind == "boom" ? (120, 40, 0.38, 1.0) : (160, 45, 0.18, 0.9);
            var o = Osc(OscType.sine, 0, t, t + dec + 0.02);
            o.freq = new Param(f0).Set(f0, t).Exp(f1, t + dec * 0.5);
            var v = new Voice { gain = new Param(1).Set(gain, t).Exp(0.001, t + dec) };
            v.srcs.Add(o);
            synth.Add(v);
            if (kind == "metal") Hit(t, "hat"); // beater click
        }

        void Hit(double t, string kind)
        {
            Log("hit", t, kind);
            double dur = 0.1, gain = 0.3;
            var v = new Voice();
            if (kind == "snare")
            {
                v.filter = FilterType.bandpass; v.ffreq = new Param(1900); v.q = 0.8; dur = 0.16; gain = 0.55;
                var o = Osc(OscType.sine, 0, t, t + 0.1);
                o.freq = new Param(220).Set(220, t).Exp(140, t + 0.05);
                var ov = new Voice { gain = new Param(1).Set(0.4, t).Exp(0.001, t + 0.09) };
                ov.srcs.Add(o);
                synth.Add(ov);
            }
            else if (kind == "clap")
            {
                // three quick bursts, then the tail
                v.filter = FilterType.bandpass; v.ffreq = new Param(1300); v.q = 1.2; dur = 0.18; gain = 0.45;
                var g = new Param(1).Set(0.0001, t);
                foreach (var d in new[] { 0, 0.011, 0.022 }) g.Set(gain, t + d).Exp(0.05, t + d + 0.009);
                v.gain = g.Set(gain * 0.7, t + 0.033).Exp(0.001, t + dur);
                v.srcs.Add(synth.Noise(t, t + dur + 0.02));
                synth.Add(v);
                return;
            }
            else if (kind == "hat") { v.filter = FilterType.highpass; v.ffreq = new Param(7500); dur = 0.04; gain = 0.18; }
            else if (kind == "hatOpen") { v.filter = FilterType.highpass; v.ffreq = new Param(6500); dur = 0.12; gain = 0.16; }
            else { v.filter = FilterType.highpass; v.ffreq = new Param(4500); dur = 0.9; gain = 0.35; }
            v.gain = new Param(1).Set(gain, t).Exp(0.001, t + dur);
            v.srcs.Add(synth.Noise(t, t + dur + 0.02));
            synth.Add(v);
        }

        void Crackle(double t)
        {
            Log("crackle", t);
            var v = new Voice { filter = FilterType.highpass, ffreq = new Param(3000) };
            v.gain = new Param(1).Set(0.04 + synth.Random() * 0.05, t).Exp(0.001, t + 0.006);
            v.srcs.Add(synth.Noise(t, t + 0.01, false, 0.9));
            synth.Add(v);
        }

        void Riser(double t, double dur)
        {
            Log("riser", t, dur);
            var v = new Voice { filter = FilterType.bandpass, q = 2, ffreq = new Param(350).Set(400, t).Exp(7000, t + dur) };
            v.gain = new Param(1).Set(0.0001, t).Exp(0.18, t + dur * 0.95).Exp(0.001, t + dur);
            var n = synth.Noise(t, t + dur + 0.02);
            n.loopStart = 0; n.offset = 0;
            v.srcs.Add(n);
            synth.Add(v);
        }

        void Bass(double t, int note, double dur)
        {
            Log("bass", t, note, dur);
            var v = new Voice { filter = FilterType.lowpass, ffreq = new Param(350).Set(900, t).Exp(250, t + dur) };
            v.gain = new Param(1).Set(0.0001, t).Exp(0.5, t + 0.008).Exp(0.001, t + dur);
            v.srcs.Add(Osc(OscType.sawtooth, Midi(note), t, t + dur + 0.02));
            var o2 = Osc(OscType.square, Midi(note) * 0.5, t, t + dur + 0.02);
            o2.gain = new Param(0.35);
            v.srcs.Add(o2);
            synth.Add(v);
        }

        /// <summary>round sine sub with a soft attack (house and hip-hop)</summary>
        void Sub(double t, int note, double dur)
        {
            Log("sub", t, note, dur);
            var v = new Voice { gain = new Param(1).Set(0.0001, t).Exp(0.55, t + 0.015).Set(0.5, t + dur * 0.6).Exp(0.001, t + dur) };
            v.srcs.Add(Osc(OscType.sine, Midi(note), t, t + dur + 0.02));
            var o2 = Osc(OscType.triangle, Midi(note) * 2, t, t + dur + 0.02);
            o2.gain = new Param(0.12);
            v.srcs.Add(o2);
            synth.Add(v);
        }

        void Chord(double t, (int off, string q) chord, double dur, string kind, int shift = 0)
        {
            Log("chord", t, chord, dur, kind, shift);
            int r = root + chord.off + shift, third = chord.q.StartsWith("m") ? 3 : 4;
            var notes = kind == "power" ? new[] { r, r + 7, r + 12 } : new[] { r + 12, r + 12 + third, r + 19 };
            var v = new Voice { filter = FilterType.lowpass };
            if (kind == "skank")
            {
                v.ffreq = new Param(350).Set(3200, t).Exp(600, t + dur);
                v.gain = new Param(1).Set(0.0001, t).Exp(0.22, t + 0.005).Exp(0.001, t + dur);
            }
            else
            {
                v.ffreq = new Param(2600);
                v.gain = new Param(1).Set(0.0001, t).Exp(0.16, t + 0.006).Set(0.16, t + dur * 0.8).Exp(0.001, t + dur);
                v.toShaper = true;
            }
            foreach (var n in notes) foreach (var det in new[] { -6, 6 }) v.srcs.Add(Osc(OscType.sawtooth, Midi(n), t, t + dur + 0.03, det));
            synth.Add(v);
        }

        /// <summary>palm-muted power chord: short, dark, distorted</summary>
        void Chug(double t, int note, double dur)
        {
            Log("chug", t, note, dur);
            var v = new Voice { filter = FilterType.lowpass, ffreq = new Param(350).Set(1600, t).Exp(350, t + dur), toShaper = true };
            v.gain = new Param(1).Set(0.0001, t).Exp(0.3, t + 0.004).Exp(0.001, t + dur);
            foreach (var n in new[] { note, note + 7 }) foreach (var det in new[] { -8, 8 }) v.srcs.Add(Osc(OscType.sawtooth, Midi(n), t, t + dur + 0.02, det));
            synth.Add(v);
        }

        /// <summary>wide detuned-saw pad with a slow swell</summary>
        void Pad(double t, (int off, string q) chord, double dur)
        {
            Log("pad", t, chord, dur);
            var v = new Voice { filter = FilterType.lowpass, q = 0.7, ffreq = new Param(350).Set(500, t).Lin(1400, t + dur * 0.5).Lin(700, t + dur) };
            v.gain = new Param(1).Set(0.0001, t).Lin(0.045, t + dur * 0.3).Set(0.045, t + dur * 0.8).Lin(0.0001, t + dur);
            var tones = TONES[chord.q];
            for (int k = 0; k < Math.Min(4, tones.Length); k++)
                foreach (var det in new[] { -12, 0, 12 }) v.srcs.Add(Osc(OscType.sawtooth, Midi(root + chord.off + tones[k]), t, t + dur + 0.05, det));
            synth.Add(v);
        }

        void Pluck(double t, int note, double dur)
        {
            Log("pluck", t, note, dur);
            var v = new Voice { filter = FilterType.lowpass, q = 4, ffreq = new Param(350).Set(4200, t).Exp(500, t + dur) };
            v.gain = new Param(1).Set(0.0001, t).Exp(0.07, t + 0.004).Exp(0.001, t + dur);
            v.srcs.Add(Osc(OscType.sawtooth, Midi(note), t, t + dur + 0.02));
            synth.Add(v);
        }

        /// <summary>Rhodes-ish electric piano: sine pairs with a bell partial that fades fast, and a 5 Hz tremolo</summary>
        void Epiano(double t, (int off, string q) chord, double dur)
        {
            Log("epiano", t, chord, dur);
            var v = new Voice { tremDepth = 0.15, tremHz = 5 };
            v.gain = new Param(1).Set(0.0001, t).Exp(0.09, t + 0.01).Exp(0.02, t + dur * 0.7).Exp(0.001, t + dur);
            var tones = TONES[chord.q];
            for (int k = 0; k < tones.Length; k++)
            {
                double hz = Midi(root + chord.off + tones[k] + (k == 0 ? 0 : 12)), s = t + k * 0.008;
                v.srcs.Add(Osc(OscType.sine, hz, s, t + dur + 0.05));
                var b = Osc(OscType.sine, hz * 4, s, t + 0.2);
                b.gain = new Param(1).Set(0.25, t).Exp(0.001, t + 0.15);
                v.srcs.Add(b);
            }
            synth.Add(v);
        }

        /// <summary>muted-trumpet stand-in: soft saw through a narrow bandpass with a little vibrato</summary>
        void Horn(double t, int note, double dur)
        {
            Log("horn", t, note, dur);
            var v = new Voice { filter = FilterType.bandpass, ffreq = new Param(1100), q = 1.5 };
            v.gain = new Param(1).Set(0.0001, t).Exp(0.08, t + 0.05).Set(0.07, t + dur * 0.7).Exp(0.001, t + dur);
            var o = Osc(OscType.sawtooth, Midi(note), t, t + dur + 0.02);
            o.vibCents = 6; o.vibHz = 5.5;
            v.srcs.Add(o);
            synth.Add(v);
        }

        void LeadNote(double t, int note, double dur, bool dirty = false)
        {
            Log("leadNote", t, note, dur, dirty);
            var v = new Voice { filter = FilterType.lowpass, ffreq = new Param(dirty ? 3000 : 2200), toShaper = dirty };
            v.gain = new Param(1).Set(0.0001, t).Exp(dirty ? 0.06 : 0.09, t + 0.01).Exp(0.001, t + dur);
            v.srcs.Add(Osc(dirty ? OscType.sawtooth : OscType.square, Midi(note), t, t + dur + 0.02));
            synth.Add(v);
        }

        void Tom(double t, double f0, double gain)
        {
            Log("tom", t, f0, gain);
            var o = Osc(OscType.triangle, 0, t, t + 0.25);
            o.freq = new Param(f0).Set(f0 * 1.6, t).Exp(f0, t + 0.08);
            var v = new Voice { gain = new Param(1).Set(gain, t).Exp(0.001, t + 0.22) };
            v.srcs.Add(o);
            synth.Add(v);
            var n = new Voice { filter = FilterType.lowpass, ffreq = new Param(900), gain = new Param(1).Set(gain * 0.5, t).Exp(0.001, t + 0.05) };
            n.srcs.Add(synth.Noise(t, t + 0.07));
            synth.Add(n);
        }
    }
}
