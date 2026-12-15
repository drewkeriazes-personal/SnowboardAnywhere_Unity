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
                    spray.Update(SprayGoldenRide.Board(s), SprayGoldenRide.Dt);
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

        static SprayFrame Frame(int i, Spray spray, int from) => new SprayFrame
        {
            Frame = i, Spawned = spray.Spawned, Head = spray.Head, Time = spray.Time,
            Records = SprayGoldenRide.NewRecords(spray.Records, from, spray.Spawned),
        };
    }
}
