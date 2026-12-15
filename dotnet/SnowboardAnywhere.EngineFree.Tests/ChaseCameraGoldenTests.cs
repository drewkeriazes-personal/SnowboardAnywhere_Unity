using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras.EditorTools;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// <see cref="Game.Cameras.ChaseCamera"/> over the camera golden's ride gives, bit for bit, the pose the Unity rig
    /// recorded (fixtures/camera/rig-golden.txt, from CameraGolden.Record). The rider's fields come from the recording and
    /// the script's ground is arithmetic only, so only the camera's own math is under test; the orbit turns, which Unity
    /// answers natively, come from the turn tape Unity recorded (CameraGolden.RecordTurns).
    /// </summary>
    public sealed class ChaseCameraGoldenTests
    {
        [Test]
        public void TheCoreReproducesTheRecordedPoses()
        {
            var (frames, tape) = CameraGoldenRide.Read(Fixture(CameraGoldenRide.Fixture, "CameraGolden.Record"));
            Assert.AreEqual(CameraGoldenRide.Frames, frames.Count, "frames");
            var turns = CameraGoldenReplay.ReadTurns(Fixture(CameraGoldenReplay.TurnFixture, "CameraGolden.RecordTurns"));
            int next = 0;
            Float3 Turn(float degrees, Float3 v)
            {
                Assert.Less(next, turns.Count, "the camera turned more often than the turn tape holds");
                var t = turns[next++];
                Assert.AreEqual(GoldenHex.Of(t.Degrees), GoldenHex.Of(degrees), $"turn {next - 1} degrees");
                Assert.AreEqual(Bits(t.V), Bits(v), $"turn {next - 1} vector");
                return t.Turned;
            }
            CameraGoldenReplay.Run(frames, tape, Turn, (f, pose, cam) =>
            {
                string off = CameraGoldenReplay.Difference(f, pose, cam);
                Assert.IsNull(off, off);
            });
            Assert.AreEqual(turns.Count, next, "every recorded turn asked for");
        }

        static string Bits(Float3 v) => $"{GoldenHex.Of(v.X)} {GoldenHex.Of(v.Y)} {GoldenHex.Of(v.Z)}";

        static string Fixture(string name, string recorder)
        {
            string path = Path.Combine(Repo.Root, name);
            if (!File.Exists(path)) Assert.Fail($"no {name}: record it in Unity with {recorder} (its summary has the command)");
            return File.ReadAllText(path);
        }
    }
}
