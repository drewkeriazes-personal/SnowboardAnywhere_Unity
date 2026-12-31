using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A cut of a <see cref="RunLog"/> as it is kept in a file: a time trial's best and a menu take hold one as text. Its
    /// layout is in docs/dev/ride.md > A run's inputs.
    /// </summary>
    public sealed class RunRecording
    {
        const int Magic = 0x52424153, Version = 2; // "SABR"

        public IReadOnlyList<RunPart> Parts { get; }
        /// <summary>the moment the cut was asked from, on the clock of its parts (s): the first may start up to a minute before</summary>
        public double From { get; }
        /// <summary>the <see cref="Tuning"/> it was ridden on; on another the inputs ride another run</summary>
        public uint TuningId { get; }

        public RunRecording(IReadOnlyList<RunPart> parts, double from) : this(parts, from, ThisTuning) { }

        RunRecording(IReadOnlyList<RunPart> parts, double from, uint tuning) { Parts = parts; From = from; TuningId = tuning; }

        /// <summary>
        /// a hash of every number in <see cref="Tuning"/> and of <see cref="EdgeTune.Real"/>, which older runs do not hold; the other
        /// feel presets are in each part's state instead
        /// </summary>
        public static readonly uint ThisTuning = HashTuning();

        static uint HashTuning()
        {
            uint h = 2166136261;
            foreach (char c in EdgeTune.Real.ToString()) h = unchecked((h ^ c) * 16777619);
            foreach (var f in typeof(Tuning).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!(f.GetValue(null) is double v)) continue;
                foreach (char c in f.Name + BitConverter.DoubleToInt64Bits(v)) h = unchecked((h ^ c) * 16777619);
            }
            return h;
        }

        public string ToText()
        {
            var to = new MemoryStream();
            using (var zip = new DeflateStream(to, CompressionLevel.Fastest, true))
            using (var w = new BinaryWriter(zip, Encoding.UTF8))
            {
                w.Write(Magic); w.Write(Version); w.Write(TuningId); w.Write(From); w.Write(Parts.Count);
                foreach (var p in Parts) Write(w, p);
            }
            return Convert.ToBase64String(to.GetBuffer(), 0, (int)to.Length);
        }

        static void Write(BinaryWriter w, RunPart p)
        {
            w.Write(p.Start); w.Write(p.Continues); w.Write(p.Unheld);
            w.Write(p.State.ToString(Formatting.None));
            w.Write(p.Inputs.Count);
            // a column at a time: a number held still then packs to almost nothing
            for (int n = 0; n < StepInput.Numbers; n++) foreach (var s in p.Inputs) w.Write(s.Number(n));
            foreach (var s in p.Inputs) w.Write(s.Buttons);
            w.Write(p.Day.Count);
            foreach (var d in p.Day) { w.Write(d.Step); foreach (double v in d.Values) w.Write(v); }
            w.Write(p.Nudges.Count);
            foreach (var n in p.Nudges) { w.Write(n.Step); w.Write(n.X); w.Write(n.Y); w.Write(n.Vx); w.Write(n.Vy); w.Write(n.Vz); }
            w.Write(p.News.Count);
            foreach (var n in p.News) { w.Write(n.Step); w.Write(n.Fall); w.Write(n.What); }
        }

        /// <summary>what <see cref="ToText"/> wrote, or null for none, a broken one or a newer game's</summary>
        public static RunRecording Read(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var packed = new MemoryStream(Convert.FromBase64String(text));
                using var r = new BinaryReader(new DeflateStream(packed, CompressionMode.Decompress), Encoding.UTF8);
                if (r.ReadInt32() != Magic || r.ReadInt32() != Version) return null;
                uint tuning = r.ReadUInt32();
                double from = r.ReadDouble();
                var parts = new List<RunPart>();
                for (int n = r.ReadInt32(); n > 0; n--) parts.Add(ReadPart(r));
                return new RunRecording(parts, from, tuning);
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is InvalidDataException || e is JsonException)
            {
                return null;
            }
        }

        static RunPart ReadPart(BinaryReader r)
        {
            var p = new RunPart { Start = r.ReadDouble(), Continues = r.ReadBoolean(), Unheld = r.ReadBoolean() };
            p.State = JObject.Parse(r.ReadString());
            int steps = r.ReadInt32();
            if (steps < 0 || steps > RunLog.PartSteps) throw new InvalidDataException($"a part of {steps} steps");
            var rows = new short[steps][];
            for (int i = 0; i < steps; i++) rows[i] = new short[StepInput.Numbers];
            for (int n = 0; n < StepInput.Numbers; n++) foreach (var row in rows) row[n] = r.ReadInt16();
            foreach (var row in rows) p.Inputs.Add(new StepInput(row, r.ReadUInt16()));
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                int step = r.ReadInt32();
                var day = new double[DayAt.Numbers];
                for (int i = 0; i < day.Length; i++) day[i] = r.ReadDouble();
                p.Day.Add(new DayAt(step, day));
            }
            for (int n = r.ReadInt32(); n > 0; n--)
                p.Nudges.Add(new NudgeAt(r.ReadInt32(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble(), r.ReadDouble()));
            for (int n = r.ReadInt32(); n > 0; n--) p.News.Add(new NewsAt(r.ReadInt32(), r.ReadBoolean(), r.ReadString()));
            return p;
        }
    }
}
