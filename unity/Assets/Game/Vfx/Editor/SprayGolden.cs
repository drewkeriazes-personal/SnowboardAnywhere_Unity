using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx.EditorTools
{
    /// <summary>
    /// Records the spray golden: <see cref="Spray"/> over <see cref="SprayGoldenRide"/>, every particle it writes, into
    /// <see cref="SprayGoldenRide.Fixture"/>. From the repo root, Editor closed (with graphics: the spray makes a
    /// GraphicsBuffer): <c>Unity.exe -batchmode -quit -projectPath unity -executeMethod
    /// SnowboardAnywhere.Game.Vfx.EditorTools.SprayGolden.Record -logFile -</c>.
    /// </summary>
    public static class SprayGolden
    {
        public static void Record()
        {
            var frames = new List<SprayFrame>();
            using (var spray = new Spray(SprayGoldenRide.Seed))
            {
                for (int i = 0; i < SprayGoldenRide.Frames; i++)
                {
                    var s = SprayGoldenRide.At(i);
                    if (s.Clear) spray.Clear();
                    int from = spray.Head;
                    spray.Update(Board(s), SprayGoldenRide.Dt);
                    for (int k = 0; k < s.Emits; k++)
                    {
                        var (p, v, life, size, kind) = SprayGoldenRide.Emit(i, k);
                        spray.Emit(p.ToVector3(), v.ToVector3(), life, size, kind);
                    }
                    spray.Commit();
                    frames.Add(Frame(i, spray, from));
                }
            }
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", SprayGoldenRide.Fixture);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, SprayGoldenRide.Write(frames, "SprayGolden.Record, Unity " + Application.unityVersion));
            Debug.Log($"SprayGolden: {frames.Count} frames into {Path.GetFullPath(path)}");
        }

        static SprayFrame Frame(int i, Spray spray, int from)
        {
            var records = new float[spray.Spawned][];
            for (int k = 0; k < records.Length; k++)
            {
                var r = spray.Records[(from + k) % Spray.Max];
                records[k] = new[] { r.p0.x, r.p0.y, r.p0.z, r.v0.x, r.v0.y, r.v0.z, r.t.x, r.t.y, r.t.z, r.t.w, r.seed };
            }
            return new SprayFrame { Frame = i, Spawned = spray.Spawned, Head = spray.Head, Time = spray.Time, Records = records };
        }

        static BoardSnow Board(SprayStep s) => new BoardSnow
        {
            Emitting = s.Emitting, OnGround = s.OnGround,
            Surface = s.Surface.ToVector3(), Forward = s.Forward.ToVector3(), Right = s.Right.ToVector3(),
            Velocity = s.Velocity.ToVector3(), Flip = s.Flip, Speed = s.Speed, Edge = s.Edge, LandingShock = s.LandingShock,
            Skid = s.Skid, Scrape = s.Scrape, HardCarve = s.HardCarve, Lean = s.Lean,
            Powder = s.Powder, Slush = s.Slush, Chop = s.Chop, Ice = s.Ice, Depth = s.Depth, Rock = s.Rock, Scree = s.Scree,
        };
    }
}
