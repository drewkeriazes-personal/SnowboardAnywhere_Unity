using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// He gets low the way boots allow: riding on the shipped sim and view, no shin leans past <see cref="RiderView.Boot"/> in any
    /// pose he holds, the hips still drop, his weight stays over the board and the boots in their bindings.
    /// </summary>
    public sealed class RiderStanceTests
    {
        const double Dt = 1 / 60.0;
        /// <summary>the hips follow the boots a little late (deg), so a pose still moving may be this far past</summary>
        const float Late = 4;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        /// <summary>what he is doing, set each frame from the time (s)</summary>
        sealed class Ride
        {
            public double speed = 8, drop, seconds = 1.5;
            public bool tuck, grab;
            public Action<Sim.Input, double> keys = (i, t) => { };
        }

        static readonly Dictionary<string, Ride> Rides = new Dictionary<string, Ride>
        {
            ["riding"] = new Ride(),
            ["tuck"] = new Ride { speed = 12, tuck = true, keys = (i, t) => i.Tuck = true },
            ["squat"] = new Ride { keys = (i, t) => i.Squat = true },
            ["jump charge"] = new Ride { keys = (i, t) => i.JumpHeld = true },
            ["landing"] = new Ride { drop = 1.5, seconds = 2 },
            ["grab"] = new Ride { drop = 8, seconds = 0.8, grab = true },
            ["toeside carve"] = new Ride { speed = 12, seconds = 0.75, keys = (i, t) => i.Steer = 1 },
            ["heelside carve"] = new Ride { speed = 12, seconds = 0.75, keys = (i, t) => i.Steer = -1 },
            ["hard toeside"] = new Ride { speed = 12, seconds = 0.6, keys = (i, t) => { i.Steer = 1; i.Squat = t > 0.25; } },
            ["hard heelside"] = new Ride { speed = 12, seconds = 0.6, keys = (i, t) => { i.Steer = -1; i.Squat = t > 0.25; } },
            ["brake"] = new Ride { speed = 12, seconds = 0.8, keys = (i, t) => i.Brake = true },
        };

        /// <summary>the ride on a 15 degree groomed plane, or `drop` m over it; `frame` sees each frame after the view's update</summary>
        void Go(Ride ride, Action<RiderView, Rider> frame, bool goofy = false, bool firstPerson = false)
        {
            var ground = new PlaneGround(15);
            var r = new Rider(ground, null) { Goofy = goofy };
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vy = ride.speed;
            r.Z = ground.groundHeight(r.X, r.Y) + ride.drop;
            r.OnGround = ride.drop == 0;
            r.Vz = r.OnGround ? -Math.Tan(15 * Math.PI / 180) * ride.speed : 0;
            var root = new GameObject("stance check");
            made.Add(root);
            var view = new RiderView(root.transform) { FirstPerson = firstPerson };
            var input = new Sim.Input();
            for (int i = 0; i < ride.seconds / Dt; i++)
            {
                ride.keys(input, i * Dt);
                r.Update(Dt, input);
                r.ApplyRenderPose();
                view.Update(r, (float)Dt, ride.tuck, ride.grab);
                r.RestoreSimPose();
                frame(view, r);
            }
            Assert.LessOrEqual(r.Crashed, 0, "still riding");
            view.Destroy();
        }

        /// <summary>how far a shin leans in its boot (deg): toward the toes, and to the side</summary>
        static (float forward, float side) ShinLean(RiderRig rig, int s)
        {
            Transform knee = rig[RiderIK.Leg[s]], foot = rig[RiderIK.Foot[s]];
            var shin = foot.InverseTransformDirection((knee.position - foot.position).normalized);
            return (Mathf.Atan2(shin.z, shin.y) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(shin.x, -1, 1)) * Mathf.Rad2Deg);
        }

        [Test]
        public void ShinsStayInTheirBoots([ValueSource(nameof(Names))] string name, [Values] bool goofy)
        {
            var ride = Rides[name];
            float forward = 0, side = 0, gap = 0, low = 9;
            Go(ride, (view, r) =>
            {
                gap = Mathf.Max(gap, view.FootGap);
                var rig = view.Rig;
                float hips = rig.board.InverseTransformPoint(rig[B.Hips].position).y;
                if (hips >= low && ride.drop > 0 && !ride.grab) return; // a landing is judged at its lowest
                low = hips;
                forward = side = 0;
                for (int s = 0; s < 2; s++)
                {
                    var lean = ShinLean(rig, s);
                    forward = Mathf.Max(forward, lean.forward);
                    side = Mathf.Max(side, Mathf.Abs(lean.side));
                }
            }, goofy);
            TestContext.WriteLine($"{name}: shins {forward:F0} deg forward, {side:F0} to the side, hips {low:F2} m over the deck");
            Assert.LessOrEqual(forward, RiderView.Boot.forward + Late, "toward the toes");
            Assert.LessOrEqual(side, RiderView.Boot.side + 1, "to the side");
            Assert.Less(gap, 0.01f, "the boots in their bindings");
        }

        static IEnumerable<string> Names => Rides.Keys;

        [TestCase("tuck", 0.76f)]
        [TestCase("jump charge", 0.62f)]
        [TestCase("squat", 0.48f)]
        [TestCase("landing", 0.7f)]
        [TestCase("grab", 0.65f)]
        public void HeStillGetsLow(string name, float most)
        {
            float low = 9, back = 0;
            Go(Rides[name], (view, r) =>
            {
                var hips = view.Rig.board.InverseTransformPoint(view.Rig[B.Hips].position);
                if (hips.y < low) (low, back) = (hips.y, -hips.x);
            });
            Assert.Less(low, most, "the pelvis over the deck (m)");
            Assert.Greater(back, 0.05f, "and back toward the heel edge (m)");
        }

        /// <summary>a held carve is still: the lift that clears the snow and the sit do not chase each other</summary>
        [TestCase(1, TestName = "a hard toeside carve is held still")]
        [TestCase(-1, TestName = "a hard heelside carve is held still")]
        public void AHeldCarveIsStill(double steer)
        {
            Vector3? was = null;
            float most = 0;
            int n = 0;
            Go(new Ride { speed = 12, seconds = 1.1, keys = (i, t) => { i.Steer = steer; i.Squat = t > 0.25; } }, (view, r) =>
            {
                var at = view.Lean.InverseTransformPoint(view.Rig[B.Hips].position);
                if (++n > 57 && was.HasValue) most = Mathf.Max(most, (at - was.Value).magnitude);
                was = at;
            });
            Assert.Less(most, 0.01f, "the hips' most in a frame (m)");
        }
    }
}
