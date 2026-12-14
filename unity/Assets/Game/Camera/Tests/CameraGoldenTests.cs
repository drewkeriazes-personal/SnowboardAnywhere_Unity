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
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "..", CameraGoldenRide.Fixture);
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

        /// <summary>the orbit's rotation is built in C# as AngleAxis builds it natively; bit for bit over a dense sweep</summary>
        [Test]
        public void TurnAboutUpIsAngleAxis()
        {
            var vs = new[]
            {
                new Vector3(0.6f, 0, 0.8f), new Vector3(-0.28f, 0, 0.96f), new Vector3(1, 0, 0), new Vector3(0.1f, 0.3f, -0.9f),
            };
            int checks = 0;
            for (float deg = -400; deg <= 400; deg += 0.37f)
            {
                foreach (var v in vs)
                {
                    var want = Quaternion.AngleAxis(deg, Vector3.up) * v;
                    var got = Float3.TurnAboutUp(deg, v.ToFloat3());
                    Assert.AreEqual(Bits(want.x), Bits(got.X), $"x at {deg:R} deg");
                    Assert.AreEqual(Bits(want.y), Bits(got.Y), $"y at {deg:R} deg");
                    Assert.AreEqual(Bits(want.z), Bits(got.Z), $"z at {deg:R} deg");
                    checks++;
                }
            }
            foreach (float deg in new[] { 180f, -180f, 180 * 0.999f, UnityMath.PI * UnityMath.Rad2Deg, -UnityMath.PI * UnityMath.Rad2Deg })
                Assert.AreEqual(Bits((Quaternion.AngleAxis(deg, Vector3.up) * vs[0]).x), Bits(Float3.TurnAboutUp(deg, vs[0].ToFloat3()).X));
            Assert.Greater(checks, 8000);
        }

        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
    }
}
