using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The drawn body over hits in a halfpipe: square to the wall up it, out over the lip and back down it, with no snap at
    /// either. Off a pipe the same air still brings him upright.
    /// </summary>
    public sealed class PipePoseTests
    {
        const double Dt = 1 / 60.0, Pitch = 18;
        GameObject _root;

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_root);

        RiderView View() => new RiderView((_root = new GameObject("pipe pose")).transform);

        [Test]
        public void HeStaysSquareToTheWallFromTheLipBackToIt()
        {
            var ground = new PlaneGround(Pitch);
            var pipe = PipeShape.Build(PipeSpec.Superpipe, 0, 0, ground.groundHeight(0, 0), 0, Pitch);
            var r = new Rider(ground, null) { Pipes = new[] { pipe } };
            double yaw = 75 * Math.PI / 180;
            pipe.Point(5, 0, 0, out double x, out double y, out double z);
            r.Reset(x, y, yaw);
            r.Z = z;
            pipe.FrameAt(pipe.At(0)).Velocity(Math.Sin(yaw) * 15, Math.Cos(yaw) * 15, out r.Vx, out r.Vy, out r.Vz);
            r.Speed = 15;
            var view = View();
            var pilot = new PipePilot(75);
            var input = new Sim.Input();
            float off = 0, step = 0;
            int air = 0;
            var last = Vector3.zero;
            for (int i = 0; i < 600 && (r.InPipe || r.Pipe.Air != null || i < 5); i++)
            {
                input.Steer = pilot.Steer(r);
                r.Update(Dt, input);
                r.ApplyRenderPose();
                view.Update(r, (float)Dt, false, false);
                r.RestoreSimPose();
                var up = view.Group.up;
                if (i > 30) step = Mathf.Max(step, Vector3.Angle(up, last));
                last = up;
                if (r.Pipe.Air == null) continue;
                air++;
                off = Mathf.Max(off, Vector3.Angle(up, WorldFrame.Dir(r.Normal)));
            }
            Assert.That(r.Crashed, Is.EqualTo(0));
            Assert.That(air, Is.GreaterThan(120), "two airs or more");
            Assert.That(off, Is.LessThan(15), "square to the wall in the air (deg)");
            Assert.That(step, Is.LessThan(6), "no snap at the lip or the landing (deg a frame)");
        }

        [Test]
        public void HoppingInOffTheDeckHeTipsOverTheLipWithNoSnap()
        {
            var ground = new PlaneGround(Pitch);
            var pipe = PipeShape.Build(PipeSpec.Superpipe, 0, 0, ground.groundHeight(0, 0), 0, Pitch);
            var r = new Rider(ground, null) { Pipes = new[] { pipe } };
            pipe.Point(40, pipe.HalfWidth + 0.3, pipe.Spec.Wall + 0.3, out double x, out double y, out double z);
            r.Reset(x, y, -Math.PI / 2);
            r.Z = z; r.OnGround = false;
            r.Vx = -2; r.Vz = 1;
            var view = View();
            float step = 0;
            int air = 0;
            var last = Vector3.zero;
            for (int i = 0; i < 120 && !r.OnGround; i++)
            {
                r.Update(Dt, new Sim.Input());
                if (r.OnGround) break;
                view.Update(r, (float)Dt, false, false);
                var up = view.Group.up;
                if (i > 0) step = Mathf.Max(step, Vector3.Angle(up, last));
                last = up;
                if (r.Pipe.Air != null) air++;
            }
            Assert.That(air, Is.GreaterThan(20), "in the pipe's air");
            Assert.That(step, Is.LessThan(12), "tips in over a few tenths of a second (deg a frame)");
        }

        [Test]
        public void OffAPipeAnAirBringsHimUpright()
        {
            var ground = new PlaneGround(Pitch);
            var r = new Rider(ground, null);
            r.Reset(0, 0, 0);
            r.Z += 20;
            r.OnGround = false;
            r.Vy = 10;
            var view = View();
            for (int i = 0; i < 40; i++)
            {
                r.Update(Dt, new Sim.Input());
                view.Update(r, (float)Dt, false, false);
            }
            Assert.That(r.OnGround, Is.False);
            Assert.That(Vector3.Angle(view.Group.up, Vector3.up), Is.LessThan(Pitch * 0.5), "seven tenths of the way upright");
        }
    }
}
