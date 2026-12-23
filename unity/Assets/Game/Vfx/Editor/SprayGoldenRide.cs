using System;
using System.Collections.Generic;
using System.Text;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Vfx.EditorTools
{
    /// <summary>what the board does on one frame of the spray golden, as the BoardSnow fields</summary>
    public struct SprayStep
    {
        public bool Emitting, OnGround, Clear;
        public Float3 Surface, Forward, Right, Velocity;
        public float Flip;
        public double Speed, Edge, LandingShock, Skid, Scrape, HardCarve, Lean;
        public double Powder, Slush, Chop, Ice, Depth, Rock, Scree;
        /// <summary>particles other emitters add after the frame's update (as a tree's boughs do)</summary>
        public int Emits;
    }

    /// <summary>one recorded frame: the count spawned, the clock, the ring's head and each new record's 14 floats</summary>
    public sealed class SprayFrame
    {
        public int Frame, Spawned, Head;
        public float Time;
        public float[][] Records;
    }

    /// <summary>
    /// The scripted board the spray golden is recorded on (Unity, <c>SprayGolden.Record</c>) and replayed on (dotnet,
    /// <c>SprayEmitterGoldenTests</c>): not emitting, groomer carves, a skid, a hockey stop, a landing in powder, the deep
    /// powder bow, spill and rooster tail, rock, scree, ice, slush, a clear, outside emits, then enough snow to wrap the
    /// ring. Arithmetic only, so both sides feed the spray the same bits.
    /// </summary>
    public static class SprayGoldenRide
    {
        public const int Frames = 800;
        public const float Dt = 1 / 60f;
        public const int Seed = 4321;
        public const string Fixture = "fixtures/spray/spray-golden.txt";

        public static SprayStep At(int i)
        {
            // the ramp in double, rounded once: what Unity's Mono computed when it recorded the golden
            float speed = i < 150 ? 12 : i < 200 ? (float)(12 - (i - 150) * (double)0.2f) : i < 320 ? 12 : i < 360 ? 1.5f : 14;
            var fwd = new Float3(0.6f, 0, 0.8f);
            var s = new SprayStep
            {
                Emitting = i >= 30,
                OnGround = i < 200 || i >= 220,
                Clear = i == 470,
                Surface = new Float3(0.2f * i, -0.05f * i, 0.3f * i),
                Forward = fwd,
                Right = new Float3(0.8f, 0, -0.6f),
                Velocity = fwd * speed + new Float3(0, -0.5f, 0),
                Flip = (i / 100) % 2 == 0 ? 1 : -1,
                Speed = speed,
                Edge = i % 80 < 40 ? 0.8 : -0.8,
                LandingShock = i >= 220 && i < 240 ? 0.8 - (i - 220) * 0.03 : 0,
                Skid = i >= 120 && i < 150 ? 0.8 : i >= 480 ? 0.3 : 0,
                Scrape = i >= 150 && i < 200 || i >= 600 ? 1 : 0,
                HardCarve = i >= 60 && i < 120 ? 0.7 : 0,
                Lean = i >= 220 && i < 360 ? (i / 40) % 3 - 1 : 0,
                Powder = i >= 220 && i < 360 || i >= 480 ? 1 : 0,
                Slush = i >= 450 && i < 470 ? 1 : 0,
                Chop = i >= 30 && i < 60 ? 0.5 : 0,
                Ice = i >= 420 && i < 450 ? 1 : 0,
                Depth = i >= 220 && i < 360 || i >= 480 ? 0.3 : 0.02,
                Rock = i >= 360 && i < 390 ? 1 : 0,
                Scree = i >= 390 && i < 420 ? 0.5 : 0,
                Emits = i >= 470 && i < 480 ? 5 : 0,
            };
            return s;
        }

        /// <summary>the k-th outside emit of frame i: where, its velocity, life, size and kind</summary>
        public static (Float3 p, Float3 v, float life, float size, float kind) Emit(int i, int k) =>
            (new Float3(i, k, 0.5f * k), new Float3(0.1f * k, 1, -0.2f), 1.5f, 0.2f, k % 2);

        public static BoardSnow Board(SprayStep s) => new BoardSnow
        {
            Emitting = s.Emitting, OnGround = s.OnGround,
            Surface = s.Surface, Forward = s.Forward, Right = s.Right, Velocity = s.Velocity, Flip = s.Flip,
            Speed = s.Speed, Edge = s.Edge, LandingShock = s.LandingShock,
            Skid = s.Skid, Scrape = s.Scrape, HardCarve = s.HardCarve, Lean = s.Lean,
            Powder = s.Powder, Slush = s.Slush, Chop = s.Chop, Ice = s.Ice, Depth = s.Depth, Rock = s.Rock, Scree = s.Scree,
        };

        /// <summary>the <paramref name="count"/> records written from slot <paramref name="from"/> on, as the golden's floats</summary>
        public static float[][] NewRecords(SprayEmitter.Record[] ring, int from, int count)
        {
            var records = new float[count][];
            for (int k = 0; k < count; k++)
            {
                var r = ring[(from + k) % SprayEmitter.Max];
                records[k] = new[] { r.P0.X, r.P0.Y, r.P0.Z, r.V0.X, r.V0.Y, r.V0.Z, r.Born, r.Life, r.Size, r.Kind, r.Seed,
                    r.SlopeX, r.SlopeZ, r.OffSnow };
            }
            return records;
        }

        public static string Write(IEnumerable<SprayFrame> frames, string source)
        {
            var sb = new StringBuilder();
            sb.Append("# spray golden: ").Append(source).Append('\n');
            foreach (var f in frames)
            {
                sb.Append("F ").Append(f.Frame).Append(' ').Append(f.Spawned).Append(' ').Append(f.Head).Append(' ')
                    .Append(GoldenHex.Of(f.Time));
                foreach (var r in f.Records)
                {
                    sb.Append(" |");
                    foreach (var v in r) sb.Append(' ').Append(GoldenHex.Of(v));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static List<SprayFrame> Read(string text)
        {
            var frames = new List<SprayFrame>();
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (!line.StartsWith("F ")) continue;
                var part = line.Substring(2).Split('|');
                var head = part[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var records = new float[part.Length - 1][];
                for (int k = 1; k < part.Length; k++)
                    records[k - 1] = Array.ConvertAll(part[k].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), GoldenHex.Float);
                frames.Add(new SprayFrame
                {
                    Frame = int.Parse(head[0]), Spawned = int.Parse(head[1]), Head = int.Parse(head[2]),
                    Time = GoldenHex.Float(head[3]), Records = records,
                });
            }
            return frames;
        }
    }
}
