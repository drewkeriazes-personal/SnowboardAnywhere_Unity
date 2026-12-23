using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The drawn body of a fall on a halfpipe's wall: down it with the sim's, never thrown over the lip and into the middle.
    /// </summary>
    public class PipeRagdollTests
    {
        const double Frame = 1.0 / 60;

        /// <summary>a standing body's joints over its boots, across, up and along (m), in RiderRig.B's order, then the head's top</summary>
        static readonly double[] Standing =
        {
            0, 1, 0, 0, 1.1, 0, 0, 1.25, 0, 0, 1.4, 0, 0, 1.55, 0, 0, 1.65, 0, 0.2, 1.45, 0, 0.45, 1.3, 0, 0.65, 1.15, 0,
            -0.2, 1.45, 0, -0.45, 1.3, 0, -0.65, 1.15, 0, 0.1, 0.95, 0, 0.15, 0.5, 0, 0.2, 0.08, 0, -0.1, 0.95, 0,
            -0.15, 0.5, 0, -0.2, 0.08, 0, 0, 1.85, 0,
        };

        [Test]
        public void ABodyOnTheWallFallsDownIt([Values(-1, 1)] int side, [Values(0.1, 0.5, 2, 4)] double under, [Values(4, 8)] double speed,
            [Values(0.05, 0.95)] double tumble)
        {
            var run = new PipeRun();
            double u = side * (run.Pipe.LipU - under);
            run.Put(40, u, -side * 70 * Plane.D, speed);
            var r = run.R;
            r.Crash(1.3);
            r.Update(Frame, new Input());
            var body = new RagdollBody();
            body.Start(OnWall(run, u), r.Vx, r.Vz, -r.Vy, 0, 0, () => tumble, r.Pack, null);
            double start = Height(run, body), top = start, step = 0;
            for (int i = 0; i < 90 && r.Crashed > 0; i++)
            {
                double x = body.px[0], y = body.py[0], z = body.pz[0];
                body.Step(Frame, r.X, r.Z, -r.Y, r.CrashMu);
                r.Update(Frame, new Input());
                step = Math.Max(step, Geom2D.Length(body.px[0] - x, body.py[0] - y, body.pz[0] - z));
                top = Math.Max(top, Height(run, body));
                Assert.That(body.px.Concat(body.py).Concat(body.pz).All(double.IsFinite));
            }
            TestContext.WriteLine($"{under} m under the lip at {speed} m/s: the hips up at most {Plane.f(top - start)} m, "
                + $"{Plane.f(step)} m a frame at most, end {Plane.f(Height(run, body))} m up");
            Assert.That(top - start, Is.LessThan(1), "not thrown up the wall: a tumble may lift the hips, half a body at most");
            Assert.That(step, Is.LessThan(0.35), "no jump in a frame");
            Assert.That(Height(run, body), Is.LessThan(start - 1), "down the wall");
        }

        static double Height(PipeRun run, RagdollBody b)
        {
            run.Pipe.Section(b.px[0], -b.pz[0], b.py[0], out _, out _, out double h);
            return h;
        }

        /// <summary>the standing joints square to the wall at `u`, where the rider is, in the ragdoll's axes (east, up, south)</summary>
        static double[] OnWall(PipeRun run, double u)
        {
            var r = run.R;
            var f = run.Pipe.FrameAt(run.Pipe.At(u));
            f.Velocity(1, 0, out double ax, out double ay, out double az);
            f.Velocity(0, 1, out double dx, out double dy, out double dz);
            var j = new double[Standing.Length];
            for (int i = 0; i < j.Length; i += 3)
            {
                double a = Standing[i], up = Standing[i + 1], d = Standing[i + 2];
                j[i] = r.X + ax * d + f.Nx * up + dx * a;
                j[i + 1] = r.Z + az * d + f.Nz * up + dz * a;
                j[i + 2] = -(r.Y + ay * d + f.Ny * up + dy * a);
            }
            return j;
        }
    }
}
