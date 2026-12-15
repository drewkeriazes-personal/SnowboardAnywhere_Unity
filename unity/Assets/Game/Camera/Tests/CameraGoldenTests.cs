using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras.EditorTools;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Tests
{
    /// <summary>
    /// The rig over the camera golden's ride puts on the camera, bit for bit, what the rig recorded before its math moved
    /// to <see cref="ChaseCamera"/> (the native LookAt, Euler, Translate and Rotate included); dotnet's
    /// ChaseCameraGoldenTests holds the math alone to the same file.
    /// </summary>
    public sealed class CameraGoldenTests
    {
        [Test]
        public void TheRigPutsTheGoldenOnTheCamera()
        {
            string path = CameraGolden.Repo(CameraGoldenRide.Fixture);
            if (!File.Exists(path))
                Assert.Fail($"no {CameraGoldenRide.Fixture}: record it with CameraGolden.Record (its summary has the command)");
            var (want, _) = CameraGoldenRide.Read(File.ReadAllText(path));
            var got = CameraGolden.Ride();
            Assert.AreEqual(want.Count, got.Count, "frames");
            for (int i = 0; i < want.Count; i++)
            {
                Assert.AreEqual(want[i].Mode, got[i].Mode, $"frame {i} mode");
                Assert.AreEqual(want[i].Home, got[i].Home, $"frame {i} home");
                for (int k = 0; k < want[i].Transform.Length; k++)
                {
                    Assert.AreEqual(Bits(want[i].Transform[k]), Bits(got[i].Transform[k]),
                        $"frame {i} transform[{k}] (pos 0-2, rot 3-6, fwd 7-9, fov 10)");
                }
            }
        }

        /// <summary>the core under Unity's Mono gives the recorded poses too, not only under dotnet</summary>
        [Test]
        public void TheCoreReplaysTheGoldenUnderMono()
        {
            int frames = 0;
            CameraGolden.Replay((f, pose, cam) =>
            {
                string off = CameraGoldenReplay.Difference(f, pose, cam);
                Assert.IsNull(off, off);
                frames++;
            });
            Assert.AreEqual(CameraGoldenRide.Frames, frames);
        }

        /// <summary>the turn tape dotnet replays is what AngleAxis gives, and what this replay asks for, in order</summary>
        [Test]
        public void TheTurnTapeIsUnitysOwnTurns()
        {
            string path = CameraGolden.Repo(CameraGoldenReplay.TurnFixture);
            if (!File.Exists(path))
                Assert.Fail($"no {CameraGoldenReplay.TurnFixture}: record it with CameraGolden.RecordTurns (its summary has the command)");
            var want = CameraGoldenReplay.ReadTurns(File.ReadAllText(path));
            var got = CameraGolden.Replay((f, pose, cam) => { });
            Assert.AreEqual(want.Count, got.Count, "turns");
            for (int i = 0; i < want.Count; i++)
            {
                float[] w = Floats(want[i]), g = Floats(got[i]);
                for (int k = 0; k < w.Length; k++)
                    Assert.AreEqual(Bits(w[k]), Bits(g[k]), $"turn {i} float {k} (degrees, v 1-3, turned 4-6)");
            }
        }

        static float[] Floats(GoldenTurn t) =>
            new[] { t.Degrees, t.V.X, t.V.Y, t.V.Z, t.Turned.X, t.Turned.Y, t.Turned.Z };

        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
    }
}
