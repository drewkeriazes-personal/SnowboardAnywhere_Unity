using System;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>His balancing on the drawn rider: the hips, chest and arms go the right way in every stance, and the boots stay put.</summary>
    public sealed class BalanceDrawnTests
    {
        const float Frame = 1 / 60f;

        struct Drawn { public Vector3 Hips, Chest, Left, Right; public float Gap; }

        /// <summary>
        /// on a rail heading north for a second and a half with the balance held; every place in metres from the rail, x to the
        /// travel's right
        /// </summary>
        static Drawn On(double balance, double turn, bool goofy, bool sw, double end = 0, JumpMode mode = JumpMode.Real)
        {
            var root = new GameObject("balancing");
            var view = new RiderView(root.transform);
            try
            {
                view.CalmBalance = true;
                var r = new Rider(new PlaneGround(0), null) { Goofy = goofy, JumpMode = mode };
                r.Reset(0, 0, 0);
                r.Switch = sw; r.Vy = r.Speed = 7;
                r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
                r.Rail.Style = turn != 0 ? GrindStyle.Boardslide : GrindStyle.FiftyFifty;
                if (turn != 0) { r.BrakeAmt = 1; r.BrakeSide = Math.Sign(turn); r.BoardYaw = turn * Math.PI / 180; }
                r.Rail.Balance = balance;
                r.Pressing = end != 0; r.PressDir = r.Lean = r.LeanTarget = end;
                r.BodyWeight = BodyWeight.Of(r);
                var d = new Drawn();
                for (int i = 0; i < 90; i++)
                {
                    view.Update(r, Frame, false, false);
                    d.Gap = Mathf.Max(d.Gap, view.FootGap);
                }
                Vector3 At(B b) => view.Rig[b].position - view.Group.position;
                (d.Hips, d.Chest, d.Left, d.Right) = (At(B.Hips), At(B.Spine2), At(B.LeftHand), At(B.RightHand));
                return d;
            }
            finally { view.Destroy(); Object.DestroyImmediate(root); }
        }

        [Test]
        public void HeLeansTheWayHeTipsAndHisFeetStay([Values(0, 90, -90)] int turn, [Values] bool goofy, [Values] bool sw)
        {
            var left = On(-0.85, turn, goofy, sw);
            var right = On(0.85, turn, goofy, sw);
            Assert.That(right.Hips.x - left.Hips.x, Is.GreaterThan(0.1f), "his hips over the side he tips to");
            Assert.That(Mathf.Max(left.Gap, right.Gap), Is.LessThan(0.02f), "the boots on the bindings");
        }

        [Test]
        public void AboutToFallHisChestIsOverThatSide([Values(0, 90, -90)] int turn, [Values] bool goofy, [Values] bool sw)
        {
            var left = On(-0.95, turn, goofy, sw);
            var right = On(0.95, turn, goofy, sw);
            Assert.That(right.Chest.x - right.Hips.x - (left.Chest.x - left.Hips.x), Is.GreaterThan(0.15f), "past his hips");
            Assert.That(Mathf.Max(left.Gap, right.Gap), Is.LessThan(0.02f), "the boots on the bindings");
        }

        [Test]
        public void InASlideTheFarArmIsUp([Values(90, -90)] int turn, [Values] bool goofy, [Values] bool sw, [Values(-1, 1)] int side)
        {
            var d = On(0.85 * side, turn, goofy, sw);
            bool leftIsFar = d.Left.x * side < d.Right.x * side;
            Assert.That(leftIsFar ? d.Left.y - d.Right.y : d.Right.y - d.Left.y, Is.GreaterThan(0.2f));
        }

        [Test]
        public void PressedToTheEndHisFeetStay([Values(-1, 1)] int end, [Values(0, 90)] int turn, [Values(-0.95, 0.95)] double balance) =>
            Assert.That(On(balance, turn, false, false, end).Gap, Is.LessThan(0.02f));

        [Test]
        public void ArcadeIsAsItWas()
        {
            Assert.That(On(0.85, 0, false, false, mode: JumpMode.Arcade).Hips.x,
                Is.EqualTo(On(0, 0, false, false, mode: JumpMode.Arcade).Hips.x).Within(1e-4f));
        }
    }
}
