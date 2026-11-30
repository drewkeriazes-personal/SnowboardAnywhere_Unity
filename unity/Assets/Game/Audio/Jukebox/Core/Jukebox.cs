using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Music
{
    /// <summary>
    /// U-77: the procedural jukebox, TS game/src/audio/Jukebox.ts line for line: each track is a seed that picks
    /// tempo, key, progression, melody and patterns, then plays a section plan a beat at a time, so every station
    /// plays something before real tracks are added and N gives a new song.
    ///  - ska: ska-punk / pop-punk, 158..183 BPM, off-beat upstrokes, power-chord choruses
    ///  - house: melodic house, 120..124 BPM, four on the floor, wide pads, plucked 16th arpeggio
    ///  - metal: 150..185 BPM, palm-muted chug riffs, double kick in the chorus, distorted lead
    ///  - hiphop: boom-bap, 85..95 BPM, swung drums, jazzy electric-piano 7th chords, vinyl crackle
    ///  - chase: Outrun war drums, drums only, endless (for Outrun's port; no playlist plays it)
    /// The instruments are in JukeboxInstruments.cs; the sound in JukeSynth. Schedule runs on the synth's clock with
    /// TS's 0.25 s lookahead; the caller calls it before each render.
    /// </summary>
    public sealed partial class Jukebox
    {
        static readonly Dictionary<string, string[]> TRACK_NAMES = new Dictionary<string, string[]>
        {
            ["ska"] = new[] { "Skank Run", "Back Bowl Blitz", "First Chair", "Corduroy Kings", "Lift Line Riot", "Goggle Tan", "Last Run Down", "Powder Day Panic", "Mongolia Bowl", "Gondola Go" },
            ["house"] = new[] { "Alpenglow", "Blue Hour", "Cloud Nine", "Snowfall Theory", "Treeline", "Morning Corduroy", "Cirrus", "Quiet Bowl", "Lantern Lift", "Long Traverse" },
            ["metal"] = new[] { "Avalanche Control", "Cornice Drop", "Double Black", "Iron Chair", "Whiteout", "Couloir", "Rock Band Steeps", "Frostbite", "No Fall Zone", "Bulletproof" },
            ["hiphop"] = new[] { "Lift Line Cipher", "Fresh Tracks", "Apres Loop", "Chairlift Notes", "Village Corner", "Warm Gloves", "Cold Coffee", "Slow Gondola", "Gate Six", "Night Groom" },
            ["chase"] = new[] { "War Drums" },
        };
        static readonly string[] STYLES = { "ska", "house", "metal", "hiphop", "chase" };

        static (int, string)[] C(params (int, string)[] c) => c;
        static readonly Dictionary<string, (int off, string q)[][]> PROGRESSIONS = new Dictionary<string, (int, string)[][]>
        {
            ["ska"] = new[]
            {
                C((0, "M"), (7, "M"), (9, "m"), (5, "M")), C((0, "M"), (5, "M"), (7, "M"), (7, "M")), C((9, "m"), (5, "M"), (0, "M"), (7, "M")),
                C((0, "M"), (5, "M"), (9, "m"), (7, "M")), C((2, "m"), (7, "M"), (0, "M"), (0, "M")),
            },
            ["house"] = new[] { C((0, "m7"), (8, "M7"), (3, "M"), (10, "M")), C((0, "m"), (10, "M"), (8, "M7"), (10, "M")), C((8, "M7"), (10, "M"), (0, "m7"), (0, "m7")), C((0, "m9"), (5, "m7"), (8, "M7"), (7, "m")) },
            ["metal"] = new[] { C((0, "m"), (8, "M"), (10, "M"), (0, "m")), C((0, "m"), (1, "M"), (0, "m"), (10, "M")), C((0, "m"), (5, "m"), (8, "M"), (7, "M")), C((0, "m"), (3, "M"), (10, "M"), (8, "M")) },
            ["hiphop"] = new[] { C((2, "m9"), (7, "7"), (0, "M7"), (0, "M7")), C((0, "m9"), (5, "m7"), (10, "7"), (3, "M7")), C((0, "m7"), (8, "M7"), (5, "m7"), (7, "7")), C((5, "M7"), (4, "m7"), (2, "m7"), (0, "M7")) },
            ["chase"] = new[] { C((0, "m")) },
        };
        static readonly Dictionary<string, (string s, double bars)[]> PLANS = new Dictionary<string, (string, double)[]>
        {
            ["ska"] = new[] { ("intro", 4.0), ("verse", 8), ("chorus", 8), ("verse", 8), ("chorus", 8), ("bridge", 8), ("chorus", 8), ("chorus", 8) },
            ["house"] = new[] { ("intro", 8.0), ("build", 8), ("drop", 16), ("break", 8), ("drop", 16), ("outro", 8) },
            ["metal"] = new[] { ("intro", 4.0), ("verse", 8), ("chorus", 8), ("verse", 8), ("chorus", 8), ("bridge", 8), ("chorus", 8) },
            ["hiphop"] = new[] { ("intro", 4.0), ("verse", 16), ("chorus", 8), ("verse", 16), ("chorus", 8), ("outro", 4) },
            ["chase"] = new[] { ("drop", 1e9) },
        };
        static readonly Dictionary<string, int[]> TONES = new Dictionary<string, int[]>
        {
            ["M"] = new[] { 0, 4, 7 }, ["m"] = new[] { 0, 3, 7 }, ["m7"] = new[] { 0, 3, 7, 10 }, ["M7"] = new[] { 0, 4, 7, 11 }, ["7"] = new[] { 0, 4, 7, 10 }, ["m9"] = new[] { 0, 3, 7, 10, 14 },
        };

        readonly JukeSynth synth;
        int nextBeat;
        double nextTime;
        /// <summary>when the breath after the last bar ends (TS endTimer), on the synth's clock; -1 when none</summary>
        double endAt = -1;
        public int bpm = 170, root = 52, seed;
        public (int off, string q)[] prog = PROGRESSIONS["ska"][0];
        public Rng rnd = new Rng();
        public List<int> lead = new List<int>();
        int leadPos;
        /// <summary>metal: 8 eighth-note chug offsets per bar, null a rest</summary>
        public int?[] riff = new int?[0];
        /// <summary>house: chord-tone indices for the 16th pluck</summary>
        public int[] arp = new int[0];
        /// <summary>hiphop: 8 eighths per bar</summary>
        public bool[] kickPat = new bool[0];
        public string style = "ska";
        public bool playing;
        /// <summary>the tests: every instrument call, as the TS recorder logs it</summary>
        public List<object[]> log;

        public Jukebox(JukeSynth synth) { this.synth = synth; }

        public static string TrackName(string style, int seed) { var n = TRACK_NAMES[style]; return n[seed % n.Length]; }
        public string trackName => TrackName(style, seed);

        /// <summary>start a track by seed in a style, its first beat 0.1 s after the synth's clock</summary>
        public void Play(int seed, string style)
        {
            Stop();
            this.style = style;
            this.seed = Math.Abs(seed);
            var r = rnd = new Rng(this.seed * 7919.0 + 13 + Array.IndexOf(STYLES, style) * 104729.0);
            var progs = PROGRESSIONS[style];
            prog = progs[(int)Math.Floor(r.next() * progs.Length)];
            int[] scale;
            int R(int lo, int n) => lo + (int)Math.Floor(r.next() * n);
            if (style == "ska") { bpm = R(158, 26); root = R(48, 10); scale = new[] { 0, 2, 4, 7, 9, 12, 14, 16 }; }
            else if (style == "house") { bpm = R(120, 5); root = R(45, 8); scale = new[] { 0, 3, 5, 7, 10, 12, 15, 17 }; }
            else if (style == "metal") { bpm = R(150, 36); root = R(38, 4); scale = new[] { 0, 3, 5, 7, 10, 12, 15, 17 }; }
            else if (style == "chase") { bpm = R(148, 8); root = 40; scale = new[] { 0, 3, 5, 7, 10, 12 }; }
            else { bpm = R(85, 11); root = R(48, 8); scale = new[] { 0, 3, 5, 7, 10, 12, 15, 17 }; }
            // lead: 32 notes on the scale, a random walk
            int i = 3; lead = new List<int>();
            for (int k = 0; k < 32; k++) { i = Math.Max(0, Math.Min(scale.Length - 1, i + (int)Math.Floor(r.next() * 5) - 2)); lead.Add(scale[i]); }
            leadPos = 0;
            // metal riff: mostly root chugs, a few accents on b2, b3, b5, 5
            int[] accents = { 1, 3, 6, 7, 12 };
            riff = new int?[8];
            for (int k = 0; k < 8; k++) riff[k] = k == 0 ? 0 : r.next() < 0.15 ? (int?)null : r.next() < 0.25 ? accents[(int)Math.Floor(r.next() * accents.Length)] : 0;
            arp = new int[16];
            for (int k = 0; k < 16; k++) arp[k] = (int)Math.Floor(r.next() * 4);
            // boom-bap kick: always on 1, then a couple of syncopated hits
            kickPat = new[] { true, false, false, r.next() < 0.6, r.next() < 0.3, r.next() < 0.5, false, r.next() < 0.4 };
            nextBeat = 0;
            nextTime = synth.time + 0.1;
            playing = true;
        }

        public void Stop() { playing = false; endAt = -1; }

        /// <summary>true once, when the breath after the last bar is over (TS onEnded): the owner picks what plays next</summary>
        public bool TakeEnded()
        {
            if (endAt < 0 || synth.time < endAt) return false;
            endAt = -1;
            return true;
        }

        (string section, int barIn) SectionAt(int bar)
        {
            double b = bar;
            foreach (var (s, len) in PLANS[style])
            {
                if (b < len) return (s, (int)b);
                b -= len;
            }
            return ("end", 0);
        }

        /// <summary>schedule every beat that starts within 0.25 s of the synth's clock</summary>
        public void Schedule()
        {
            if (!playing) return;
            double beatDur = 60.0 / bpm;
            while (nextTime < synth.time + 0.25)
            {
                int beat = nextBeat, bar = beat / 4, inBar = beat % 4;
                var (section, barIn) = SectionAt(bar);
                double t = nextTime;
                if (section == "end")
                {
                    Finale(t, beatDur);
                    Stop();
                    endAt = synth.time + beatDur * 2.5;
                    return;
                }
                var chord = prog[barIn % prog.Length];
                if (style == "ska") Ska(t, beatDur, section, barIn, inBar, chord);
                else if (style == "house") House(t, beatDur, section, barIn, inBar, chord);
                else if (style == "metal") Metal(t, beatDur, section, barIn, inBar, chord);
                else if (style == "chase") Chase(t, beatDur, barIn, inBar);
                else Hiphop(t, beatDur, section, barIn, inBar, chord);
                nextBeat++;
                nextTime += beatDur;
            }
        }

        void Finale(double t, double beatDur)
        {
            var c = prog[0];
            if (style == "house") { Pad(t, c, beatDur * 6); Kick(t, "house"); }
            else if (style == "hiphop") Epiano(t, c, beatDur * 4);
            else { Hit(t, "crash"); Chord(t, c, beatDur * 2, "power"); }
        }

        int NextLead() => lead[leadPos++ % lead.Count];

        // ---------------------------------------------------------------- styles (one quarter-note beat each)
        void Ska(double t, double bd, string section, int barIn, int inBar, (int off, string q) chord)
        {
            bool half = section == "bridge";
            if (section != "intro" || barIn >= 1)
            {
                if (half) { if (inBar == 0) Kick(t, "rock"); if (inBar == 2) Hit(t, "snare"); Hit(t, "hat"); Hit(t + bd / 2, "hat"); }
                else
                {
                    if (inBar % 2 == 0) Kick(t, "rock"); else Hit(t, "snare");
                    if (section == "chorus" && inBar == 3) Kick(t + bd / 2, "rock");
                    Hit(t, "hat"); Hit(t + bd / 2, "hatOpen");
                }
                if (inBar == 3 && barIn % 4 == 3) Fill(t + bd / 2, bd / 2);
            }
            // bass: root on the beat, fifth / octave / approach on the off-beat
            int rootNote = root + chord.off;
            int bassOff = new[] { 7, 12, 7, inBar == 3 ? -1 : 0 }[inBar];
            Bass(t, rootNote - 12, bd * 0.45);
            if (!half || inBar % 2 == 1) Bass(t + bd / 2, rootNote - 12 + bassOff, bd * 0.4);
            if (section == "verse") Chord(t + bd / 2, chord, bd * 0.22, "skank");
            else if (section == "chorus") { Chord(t, chord, bd * 0.48, "power"); Chord(t + bd / 2, chord, bd * 0.45, "power"); }
            else if (section == "bridge") { if (inBar == 0) Chord(t, chord, bd * 3.5, "power"); }
            if (section == "chorus")
            {
                LeadNote(t, root + 12 + NextLead(), bd * 0.5);
                if (inBar % 2 == 1) LeadNote(t + bd / 2, root + 12 + NextLead(), bd * 0.4);
            }
        }

        void House(double t, double bd, string section, int barIn, int inBar, (int off, string q) chord)
        {
            bool full = section == "drop";
            if (section != "break") Kick(t, "house");
            if (section != "intro" || barIn >= 4) Hit(t + bd / 2, "hatOpen");
            if (full || section == "build") { Hit(t, "hat"); Hit(t + bd / 4, "hat"); Hit(t + bd * 3 / 4, "hat"); }
            if (full && inBar % 2 == 1) Hit(t, "clap");
            // rolling off-beat sub bass
            if (section != "intro" && section != "break") Sub(t + bd / 2, root - 12 + chord.off, bd * 0.45);
            // pads: one long chord per bar
            if (inBar == 0 && section != "intro") Pad(t, chord, bd * 4);
            // plucked 16th arpeggio over the chord tones
            if (full || section == "break")
            {
                var tones = TONES[chord.q];
                for (int s = 0; s < 4; s++)
                {
                    int idx = arp[(inBar * 4 + s) % 16];
                    Pluck(t + s * bd / 4, root + 12 + chord.off + tones[idx % tones.Length] + (idx >= tones.Length ? 12 : 0), bd * 0.22);
                }
            }
            // riser noise sweep into the drop
            if (section == "build" && barIn == 7 && inBar == 0) Riser(t, bd * 4);
            if (section == "break" && barIn == 7 && inBar == 0) Riser(t, bd * 4);
            if (section == "drop" && barIn == 0 && inBar == 0) Hit(t, "crash");
        }

        void Metal(double t, double bd, string section, int barIn, int inBar, (int off, string q) chord)
        {
            int rootNote = root + chord.off;
            if (section == "intro")
            {
                if (inBar == 0) { Chord(t, chord, bd * 3.8, "power", -12); Hit(t, "crash"); Kick(t, "metal"); }
                if (barIn == 3) { Hit(t, "snare"); Hit(t + bd / 2, "snare"); }
                return;
            }
            if (section == "verse")
            {
                // palm-muted chug riff in eighths, kick doubles the riff, snare on 2 and 4
                for (int e = 0; e < 2; e++)
                {
                    var off = riff[inBar * 2 + e];
                    if (off == null) continue;
                    Chug(t + e * bd / 2, rootNote + off.Value, bd * 0.32);
                    Kick(t + e * bd / 2, "metal");
                }
                if (inBar % 2 == 1) Hit(t, "snare");
                Hit(t, "hat"); Hit(t + bd / 2, "hat");
            }
            else if (section == "chorus")
            {
                // open power chords and a double-kick 16th roll
                if (inBar % 2 == 0) Chord(t, chord, bd * 1.9, "power", -12);
                for (int s = 0; s < 4; s++) Kick(t + s * bd / 4, "metal");
                if (inBar % 2 == 1) Hit(t, "snare");
                if (inBar == 0 && barIn % 4 == 0) Hit(t, "crash");
                LeadNote(t, rootNote + 24 + NextLead(), bd * 0.9, true);
            }
            else
            {
                // bridge: half-time, sustained chord, the lead takes eighth-note runs
                if (inBar == 0) { Chord(t, chord, bd * 3.8, "power", -12); Kick(t, "metal"); }
                if (inBar == 2) Hit(t, "snare");
                Hit(t, "hatOpen");
                LeadNote(t, rootNote + 24 + NextLead(), bd * 0.45, true);
                LeadNote(t + bd / 2, rootNote + 24 + NextLead(), bd * 0.45, true);
            }
            Bass(t, rootNote - 12, bd * 0.45);
            Bass(t + bd / 2, rootNote - 12, bd * 0.4);
            if (inBar == 3 && barIn % 4 == 3) Fill(t + bd / 2, bd / 2);
        }

        void Hiphop(double t, double bd, string section, int barIn, int inBar, (int off, string q) chord)
        {
            double swing = bd * 0.6; // swung eighth
            // vinyl crackle all the way through
            for (int k = 0; k < 3; k++) if (rnd.next() < 0.6) Crackle(t + rnd.next() * bd);
            // electric piano: chord on 1, a pushed re-hit on the and of 2
            if (inBar == 0) Epiano(t, chord, bd * 1.8);
            if (inBar == 1 && section != "outro") Epiano(t + swing, chord, bd * 1.2);
            if (section == "intro" || section == "outro") return;
            // boom-bap: kick pattern on swung eighths, snare on 2 and 4, hats on every eighth
            for (int e = 0; e < 2; e++)
            {
                double at = t + (e == 1 ? swing : 0);
                if (kickPat[inBar * 2 + e]) Kick(at, "boom");
                Hit(at, "hat");
            }
            if (inBar % 2 == 1) Hit(t, "snare");
            // upright-ish bass following the kick on the root
            if (inBar == 0) Sub(t, root - 12 + chord.off, bd * 0.9);
            if (inBar == 2) Sub(t + swing, root - 12 + chord.off + 7, bd * 0.5);
            // the hook gets a muted horn line
            if (section == "chorus" && (inBar == 0 || inBar == 2)) Horn(t + (inBar == 2 ? swing : 0), root + 12 + NextLead(), bd * 0.8);
        }

        /// <summary>war drums: a taiko boom on 1 and 3, toms in 16ths with accents, a snare crack on 4, a crash every four bars</summary>
        void Chase(double t, double bd, int barIn, int inBar)
        {
            if (inBar == 0 || inBar == 2) Kick(t, "boom");
            if (inBar == 3) Hit(t + bd / 2, "snare");
            for (int s = 0; s < 4; s++)
            {
                bool accent = s == 0 || (inBar == 1 && s == 2) || (inBar == 3 && s == 1);
                if (accent || rnd.next() < 0.5) Tom(t + s * bd / 4, accent ? 95 : 130, accent ? 0.55 : 0.28);
            }
            if (inBar == 0 && barIn % 4 == 0) Hit(t, "crash");
            if (inBar == 3 && barIn % 8 == 7) for (int s = 0; s < 8; s++) Tom(t + s * bd / 8, 80 + s * 12, 0.4);
        }

        void Fill(double t, double step) { for (int i = 0; i < 2; i++) Hit(t + i * step / 2, "snare"); }
    }
}
