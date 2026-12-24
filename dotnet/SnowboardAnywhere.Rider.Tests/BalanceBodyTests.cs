using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The body as it balances, from the sim's own state: which way, how far, how smoothly, and that it settles. `Nose` is where the
    /// rider's own front is, so a side read here is the one seen on the hill in every stance.
    /// </summary>
    public sealed class BalanceBodyTests
    {
        const float Frame = 1 / 60f;

        static Sim.Rider Standing(bool goofy = false, bool sw = false)
        {
            var r = new Sim.Rider(new PlaneGround(0), null) { Goofy = goofy, PressMode = PressMode.On };
            r.Reset(0, 0, 0);
            r.Switch = sw; r.Vy = r.Speed = 7;
            return r;
        }

        /// <summary>on a rail straight ahead, the board `turn` degrees right of his travel, tipping `balance` to its right</summary>
        static Sim.Rider OnRail(double balance, double stick = 0, double turn = 0, bool goofy = false, bool sw = false)
        {
            var r = Standing(goofy, sw);
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
            r.BoardYaw = turn * Math.PI / 180;
            r.Rail.Balance = balance; r.Rail.Corr = stick;
            return r;
        }

        static Sim.Rider Pressed(double end, double toNose, double stick = 0, bool goofy = false, bool sw = false)
        {
            var r = Standing(goofy, sw);
            r.Pressing = true; r.PressDir = r.Lean = end; r.PressBalance = toNose; r.PbCorr = stick;
            return r;
        }

        /// <summary>RiderView's: -1 while the board is drawn turned round</summary>
        static float Facing(Sim.Rider r) => r.Switch != r.Goofy ? -1 : 1;

        static BalanceBody.Pose Held(Sim.Rider r, float seconds = 1, bool calm = true, float share = 1)
        {
            var b = new BalanceBody { Calm = calm, Share = share * (calm ? 2 : 1) };
            for (float t = 0; t < seconds; t += Frame) b.Step(BodyWeight.Of(r), Facing(r), true, Frame);
            return b.Now;
        }

        [Test]
        public void OnARailHisHipsGoWithTheTipAndHisChestAgainstIt([Values] bool goofy, [Values] bool sw, [Values(-1, 1)] int side)
        {
            var r = OnRail(0.55 * side, goofy: goofy, sw: sw);
            var p = Held(r);
            // the toes are on the travel's right riding regular, on its left goofy or switch, not both
            float toes = side * Facing(r);
            Assert.That(p.Across * toes, Is.InRange(0.02, 0.08), "hips toward the edge he tips over");
            Assert.That(p.Pitch * toes, Is.InRange(-0.3, -0.05), "chest back the other way");
            Assert.That(p.Swing * toes, Is.LessThan(-0.1), "arms too");
            Assert.That(p.RightArm, Is.GreaterThan(0.04), "both up");
            Assert.That(p.LeftArm, Is.GreaterThan(p.RightArm), "not as a bird");
            Assert.That(p.Along, Is.EqualTo(0).Within(1e-4));
        }

        /// <summary>frontside or backside, the board is across, so he tips over an end of it: the far arm is the one uphill of that</summary>
        [Test]
        public void InASlideTheArmOnTheFarSideRises([Values(-90, 90)] int turn, [Values] bool goofy, [Values] bool sw, [Values(-1, 1)] int side)
        {
            var r = OnRail(0.55 * side, turn: turn, goofy: goofy, sw: sw);
            var p = Held(r);
            // the rig's left arm is over the drawn nose: which side of the travel is that?
            double left = Math.Sign(turn) * Facing(r);
            float near = left == side ? p.LeftArm : p.RightArm, far = left == side ? p.RightArm : p.LeftArm;
            Assert.That(far, Is.InRange(0.2, 0.8));
            Assert.That(near, Is.InRange(-0.3, -0.05));
            Assert.That(p.Roll * left * side, Is.LessThan(-0.08), "the chest leans away from the end he tips to");
            Assert.That(p.Across, Is.EqualTo(0).Within(1e-3));
        }

        [Test]
        public void InAPressHeAnswersTheEndItRunsTo([Values(-1, 1)] int end, [Values] bool goofy, [Values] bool sw, [Values(-1, 1)] int over)
        {
            var r = Pressed(end, 0.55 * over, goofy: goofy, sw: sw);
            var p = Held(r);
            float nose = over * Facing(r);
            Assert.That(p.Along * nose, Is.GreaterThan(0.01));
            Assert.That(p.Roll * nose, Is.LessThan(-0.08));
            Assert.That(nose > 0 ? p.RightArm : p.LeftArm, Is.GreaterThan(0.2));
        }

        [Test]
        public void TheStickPullsHimBeforeTheBalanceMoves([Values(-1, 1)] int way)
        {
            var rail = Held(OnRail(0, way)); var press = Held(Pressed(1, 0, way));
            Assert.That(rail.Across * way, Is.InRange(0.08, 0.12), "a lean moves his hips");
            Assert.That(rail.Pitch * way, Is.InRange(0.15, 0.25), "and his chest with them");
            Assert.That((press.Along * way, press.Roll * way), Is.EqualTo((rail.Across * way, rail.Pitch * way)).Within(1e-3));
        }

        [Test]
        public void SmallWhenAllIsWellAndLargerTowardTheEnd()
        {
            float Moves(double b) { var p = Held(OnRail(b)); return Math.Abs(p.Across) + Math.Abs(p.Pitch) + p.Drop; }
            float none = Moves(0), little = Moves(0.2), half = Moves(0.5), most = Moves(0.95);
            Assert.That(none, Is.LessThan(0.02));
            Assert.That(little - none, Is.LessThan(0.15 * (most - none)));
            Assert.That(most - half, Is.GreaterThan(half - none), "most of it comes late");
        }

        /// <summary>past the red's start he goes over the side he falls to; in the amber his chest still counters</summary>
        [Test]
        public void InTheRedAllOfHimGoesOverTheSideHeFallsTo([Values] bool goofy, [Values] bool sw, [Values(-1, 1)] int side)
        {
            var amber = OnRail(0.45 * side, goofy: goofy, sw: sw);
            var red = OnRail(0.95 * side, goofy: goofy, sw: sw);
            float toes = side * Facing(red);
            Assert.That((Tipping.Held(amber).Near, Tipping.Held(red).Near), Is.EqualTo((0.2, 0.95)).Within(0.1));
            Assert.That(Held(amber).Pitch * toes, Is.LessThan(-0.05));
            var p = Held(red);
            Assert.That(p.Pitch * toes, Is.GreaterThan(0.25));
            Assert.That(p.Lean * toes, Is.InRange(0.12, 0.2));
            Assert.That(Math.Min(p.LeftArm, p.RightArm), Is.GreaterThan(0.4), "both arms up");
            var slide = Held(OnRail(0.95 * side, turn: 90, goofy: goofy, sw: sw));
            Assert.That(slide.Roll * toes, Is.GreaterThan(0.12), "over the end that is on that side");
            Assert.That(slide.Lean, Is.EqualTo(0).Within(0.01));
            var back = Held(OnRail(0.95 * side, -side, goofy: goofy, sw: sw));
            Assert.That(Math.Abs(back.Lean), Is.LessThan(0.05), "pushing back he has it in hand again");
        }

        /// <summary>small in the amber, wide and quick in the red, and never both arms the same way at once</summary>
        [Test]
        public void HisArmsCircleAsHeGoes()
        {
            (float most, double together, int turns) Circle(double balance, bool calm = false)
            {
                var b = new BalanceBody { Calm = calm };
                float most = 0, was = 0; double sum = 0; int turns = 0;
                for (int i = 0; i < 240; i++)
                {
                    b.Step(BodyWeight.Of(OnRail(balance)), 1, true, Frame);
                    var p = b.Now;
                    most = Math.Max(most, Math.Abs(p.LeftOut)); sum += p.LeftOut * p.RightOut + p.LeftFront * p.RightFront;
                    if (p.LeftFront > 0 && was <= 0) turns++;
                    was = p.LeftFront;
                }
                return (most, sum, turns);
            }
            var green = Circle(0.2); var amber = Circle(0.45); var red = Circle(0.95);
            Assert.That(green.most, Is.LessThan(1e-3));
            Assert.That(amber.most, Is.InRange(0.02, 0.15));
            Assert.That(red.most, Is.InRange(0.4, 0.6));
            Assert.That(red.turns, Is.GreaterThan(amber.turns));
            Assert.That(red.together, Is.LessThan(0), "out of step");
            Assert.That(Circle(0.95, calm: true).most, Is.EqualTo(0), "Reduce motion: he leans, his arms stay still");
        }

        [Test]
        public void ASaveIsTheLargestMoveHeMakes()
        {
            var save = Held(OnRail(0.8, -1));
            var lost = Held(OnRail(0.8));
            Assert.That(save.Drop, Is.GreaterThan(lost.Drop + 0.03), "he drops into it");
            Assert.That(save.Across, Is.LessThan(lost.Across - 0.04), "and drives his hips back");
            var all = new[] { save, lost, Held(OnRail(1, 1)), Held(Pressed(1, 1, 1)), Held(Pressed(-1, -1, 1)) };
            Assert.That(all.Max(p => Math.Abs(p.Across) + Math.Abs(p.Along)), Is.LessThan(0.22), "within reach of his feet (m)");
            Assert.That(all.Max(p => p.Drop), Is.LessThan(0.12));
        }

        [Test]
        public void HeSettlesWhenCentred()
        {
            var b = new BalanceBody { Calm = true };
            for (int i = 0; i < 60; i++) b.Step(BodyWeight.Of(OnRail(0.9)), 1, true, Frame);
            for (int i = 0; i < 36; i++) b.Step(BodyWeight.Of(OnRail(0)), 1, true, Frame);
            Assert.That(Math.Abs(b.Now.Across) + Math.Abs(b.Now.Pitch) + Math.Abs(b.Now.LeftArm), Is.LessThan(0.02));
            for (int i = 0; i < 60; i++) b.Step(BodyWeight.Of(OnRail(0.9)), 1, false, Frame);
            Assert.That((b.Now.Arms, Math.Abs(b.Now.Drop) < 1e-3), Is.EqualTo((0f, true)), "seated or down");
        }

        /// <summary>a real grind and a real press, steered late, drawn at each frame rate and on uneven frames</summary>
        [Test]
        public void ItMovesTheSameAtAnyFrameRateWithoutAJump([Values(30, 60, 144, 240, 0)] int fps)
        {
            var (most, jolt) = Rode(fps);
            var (fine, _) = Rode(480);
            Assert.That(most, Is.EqualTo(fine).Within(0.15 * fine));
            Assert.That(jolt, Is.LessThan(1.2), "the quickest his hips go (m/s)");
        }

        static (float most, double jolt) Rode(int fps)
        {
            var r = new Sim.Rider(new PlaneGround(0), null) { Jibs = new[] { JibShape.Build(JibType.Rail, JibProfile.Flat, 14, 0, 0, 0, 0, 0) } };
            r.Reset(0, 1, 0);
            r.Z = r.Jibs[0].TopAt(1, out _) + 0.05; r.Vy = 6; r.Vz = -0.5; r.OnGround = false; r.X = 0.25;
            var b = new BalanceBody(); var input = new Input();
            float most = 0, was = 0; double jolt = 0, t = 0;
            for (int i = 0; t < 1.6; i++)
            {
                double dt = fps > 0 ? 1.0 / fps : i % 3 == 0 ? 0.03 : 0.007;
                input.Steer = Math.Clamp(-4 * r.Rail.Balance, -1, 1);
                r.Update(dt, input);
                b.Step(r.BodyWeight, 1, true, (float)dt);
                jolt = Math.Max(jolt, Math.Abs(b.Now.Across - was) / dt);
                was = b.Now.Across; most = Math.Max(most, Math.Abs(was));
                t += dt;
            }
            return (most, jolt);
        }

        [Test]
        public void TurnedRoundUnderHimNothingMoves()
        {
            foreach (var r in new[] { OnRail(0.7, 0.5, 80), Pressed(1, 0.7, 0.5) })
            {
                var before = Held(r);
                r.TurnRound();
                var after = Held(r);
                Assert.That((after.Across, after.Along, after.Roll), Is.EqualTo((before.Across, before.Along, before.Roll)).Within(1e-4));
            }
        }

        [Test]
        public void ReduceMotionHalvesItAndStopsTheSmallMoves()
        {
            var r = OnRail(0.9);
            var b = new BalanceBody { Calm = true };
            for (int i = 0; i < 90; i++) b.Step(BodyWeight.Of(r), 1, true, Frame);
            float at = b.Now.Across;
            Assert.That(at, Is.EqualTo(Held(r, calm: true).Across / 2).Within(1e-3));
            for (int i = 0; i < 90; i++) { b.Step(BodyWeight.Of(r), 1, true, Frame); Assert.That(b.Now.Across, Is.EqualTo(at).Within(1e-4)); }
            Assert.That(Held(r, share: 0).Drop, Is.EqualTo(0));
        }

        [Test]
        public void ANaNStandsHimUp()
        {
            var p = Held(OnRail(double.NaN, double.NaN));
            Assert.That(new[] { p.Across, p.Along, p.Drop, p.Pitch, p.Roll, p.LeftArm, p.RightArm, p.Swing, p.Arms }.All(float.IsFinite));
        }

        [Test]
        public void NothingToBalanceIsNoWeight()
        {
            void None(string why, Action<Sim.Rider> set)
            {
                var r = OnRail(0.8, 0.5);
                set(r);
                Assert.That(BodyWeight.Of(r), Is.EqualTo(default(BodyWeight)), why);
            }
            None("Arcade", r => r.JumpMode = JumpMode.Arcade);
            None("no cue", r => r.GrindKnobs = GrindTune.Parse("cue=0", JumpMode.Real));
            None("down", r => r.Crashed = 1);
            None("on skis", r => r.Discipline = Discipline.Ski);
            None("riding", r => r.Rail.Jib = null);
            None("on foot", r => r.IsOnFoot = true);
        }

        [Test]
        public void ASlideAndTheLimitShowFaintly()
        {
            var r = Standing();
            r.BrakeAmt = r.BrakeSide = 1; r.BoardYaw = Math.PI / 2; r.WeightAcross.At = 1;
            var slide = Held(r);
            Assert.That(slide.Along, Is.InRange(0.02, 0.045), "the stick to the right is over his nose, the board across to the right");
            r.WeightAcross.At = 0; r.Washout = 0.9;
            Assert.That(Held(r).Across, Is.InRange(0.002, 0.03), "going down on the edge he stands on");
            r.Washout = 0; r.CatchRisk = 3;
            Assert.That(Held(r).Across, Is.InRange(-0.03, -0.002), "over the edge that leads");
        }
    }
}
