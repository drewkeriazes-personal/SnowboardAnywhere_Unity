using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The drawn board on the sim's own edge in Realistic (<see cref="BoardFollow"/>), fed as RiderView feeds it: never further
    /// over than the edge, no jerks when he taps from side to side, flat when the edge is. And the capped follow the lean shares.
    /// </summary>
    public sealed class BoardFollowTests
    {
        const float Frame = 1 / 60f, Lag = 0.08f, Rate = 5;
        /// <summary>RiderPoseCheckTests' limit on a change of velocity (rad per frame^2)</summary>
        const float Kink = 0.04f;

        sealed class Run
        {
            public readonly Sim.Rider R;
            public readonly Follow Roll = new Follow();
            public readonly List<float> Drawn = new List<float>();
            public float Past, Edge;
            /// <summary>false: the edge ahead is the edge now, as in a replay</summary>
            public bool Ahead = true;
            readonly Input _input = new Input();

            public Run(double v)
            {
                R = new Sim.Rider(new PlaneGround(15), null) { SnowTriggers = SnowTriggers.Dig };
                R.Surface.Groomed = 1;
                R.Reset(0, 0, 0);
                R.Z = R.Pack.groundHeight(0, 0);
                R.Vy = R.Speed = v; R.Vz = -Math.Tan(15 * Math.PI / 180) * v;
            }

            float Face => R.Switch != R.Goofy ? -1 : 1;

            public void Draw(float dt)
            {
                Edge = Face * (float)R.Edge;
                float ahead = Ahead ? Face * (float)R.PredictEdge(BoardFollow.Look) : Edge, asked = Ahead ? Face * (float)R.EdgeTarget : Edge;
                BoardFollow.Step(Roll, Edge, ahead, asked, Lag, Rate, dt);
                Drawn.Add(Roll.x);
                if (Roll.x * Edge > 0) Past = Math.Max(Past, Math.Abs(Roll.x) - Math.Abs(Edge));
            }

            public Run Steer(double steer, int frames, float dt = Frame)
            {
                _input.Steer = steer;
                for (int i = 0; i < frames; i++) { R.Update(dt, _input); Draw(dt); }
                Assert.That(R.Crashed, Is.LessThanOrEqualTo(0), "still riding");
                return this;
            }

            /// <summary>leadcheck's ride: an edge held, four switches, then 22 taps</summary>
            public Run Lead(double steer = 1, int tap = 8)
            {
                Steer(-steer, 45);
                for (int t = 0; t < 4; t++) Steer(t % 2 == 0 ? steer : -steer, 50);
                for (int t = 0; t < 22; t++) Steer(t % 2 == 1 ? steer : -steer, tap);
                return this;
            }
        }

        static float Worst(IReadOnlyList<float> x)
        {
            float most = 0;
            for (int i = 2; i < x.Count; i++) most = Math.Max(most, Math.Abs(x[i] - 2 * x[i - 1] + x[i - 2]));
            return most;
        }

        [Test]
        public void OnSwitchesAndTapsItIsNeverPastTheEdgeAndNeverJerks([Values(8, 12, 14, 20)] double v,
            [Values("off", "push=120", "", "push=8", "push=5.5", "push=4")] string edge)
        {
            var run = new Run(v);
            run.R.EdgeTune = EdgeTune.Parse(edge, JumpMode.Real);
            run.Lead();
            TestContext.WriteLine($"past {run.Past:F4} rad, kink {Worst(run.Drawn):F4}");
            Assert.That(run.Past, Is.LessThan(1e-3f));
            Assert.That(Worst(run.Drawn), Is.LessThan(Kink));
        }

        /// <summary>a small quick tap turns the edge over faster than anything smooth could follow: there the edge wins</summary>
        [Test]
        public void HoweverHeTapsItIsNeverPastTheEdge([Values(0.3, 0.6, 1)] double steer, [Values(5, 7, 12)] int tap)
            => Assert.That(new Run(12).Lead(steer, tap).Past, Is.LessThan(1e-3f));

        [Test]
        public void WithNothingAheadToReadItIsStillNeverPastTheEdge()
        {
            var run = new Run(12) { Ahead = false }.Lead();
            Assert.That(run.Past, Is.LessThan(1e-3f));
        }

        [Test]
        public void AHeldEdgeIsAlmostAllDrawn([Values(-1, 1)] int side)
        {
            var run = new Run(14).Steer(side, 60);
            Assert.That(run.Roll.x / run.Edge, Is.InRange(0.94, 1));
        }

        [Test]
        public void LetGoToFlatItStopsThere([Values(-1, 1)] int side)
        {
            var run = new Run(14).Steer(side, 60);
            Assert.That(run.Roll.x * side, Is.GreaterThan(0.8), "on the edge first");
            run.Drawn.Clear();
            run.Steer(0, 40);
            foreach (float x in run.Drawn) Assert.That(x * side, Is.GreaterThan(-0.005), "not onto the other edge");
            Assert.That(run.Roll.x, Is.EqualTo(0).Within(0.01));
        }

        /// <summary>the edge, the target and the way he faces all flip, so what is drawn does not</summary>
        [Test]
        public void TurnedRoundMidCarveItStaysWhereItIs()
        {
            var run = new Run(14).Steer(1, 60);
            float was = run.Roll.x;
            run.R.TurnRound();
            run.Draw(Frame);
            Assert.That(run.Roll.x, Is.EqualTo(was).Within(0.02));
        }

        [Test]
        public void ResetMidCarveItEasesFlat()
        {
            var run = new Run(14).Steer(1, 60);
            run.Drawn.Clear();
            run.R.Reset(0, 0, 0);
            for (int i = 0; i < 40; i++) run.Draw(Frame);
            Assert.That(Worst(run.Drawn), Is.LessThan(Kink));
            foreach (float x in run.Drawn) Assert.That(x, Is.GreaterThan(-0.05));
            Assert.That(run.Roll.x, Is.EqualTo(0).Within(0.01));
        }

        [TestCase(1 / 30f)]
        [TestCase(1 / 144f)]
        [TestCase(0.25f)]
        public void AtAnyFrameRateItIsNeverPastTheEdge(float dt)
        {
            var run = new Run(12);
            for (int t = 0; t < 6; t++) run.Steer(t % 2 == 0 ? 1 : -1, (int)Math.Ceiling(0.7f / dt), dt);
            Assert.That(run.Past, Is.LessThan(1e-3f));
        }

        [Test]
        public void PausedItStaysPut()
        {
            var f = new Follow { x = 0.5f, v = 2 };
            BoardFollow.Step(f, 0.8f, 0.8f, 0.8f, Lag, Rate, 0);
            f.Ease(1, 0.09f, 0, 8, BoardFollow.Accel);
            Assert.That((f.x, f.v), Is.EqualTo((0.5f, 2f)));
        }

        [Test]
        public void WithNoLagItIsOnTheEdge()
        {
            var f = new Follow { x = -0.3f, v = 2 };
            BoardFollow.Step(f, 0.8f, 0.2f, -1, 0, Rate, Frame);
            Assert.That(f.x, Is.EqualTo(0.8f));
        }

        [Test]
        public void ABadEdgeDrawsFlatAndDoesNotStick()
        {
            var f = new Follow { x = 0.5f };
            for (int i = 0; i < 40; i++) BoardFollow.Step(f, float.NaN, float.NaN, float.NaN, Lag, Rate, Frame);
            Assert.That(f.x, Is.EqualTo(0).Within(0.01));
            for (int i = 0; i < 60; i++) BoardFollow.Step(f, 0.8f, float.NaN, 0.8f, Lag, Rate, Frame);
            Assert.That(f.x, Is.InRange(0.7, 0.8));
        }

        /// <summary>the lean's numbers (RiderView): rocked side to side it sways, no faster than its cap, with no jerk</summary>
        [Test]
        public void TheLeanSwaysWhenItsTargetFlips([Values(4, 8, 30)] int frames)
        {
            var f = new Follow();
            var x = new List<float>();
            float fastest = 0;
            for (int i = 0; i < 240; i++)
            {
                f.Ease((i / frames) % 2 == 0 ? 1 : -1, 0.09f, Frame, 8, BoardFollow.Accel);
                fastest = Math.Max(fastest, Math.Abs(f.v)); x.Add(f.x);
            }
            Assert.That(Worst(x), Is.LessThan(Kink));
            Assert.That(fastest, Is.LessThanOrEqualTo(8.001f));
            Assert.That(x, Has.All.InRange(-1.05f, 1.05f), "nor does it swing past");
        }

        [Test]
        public void DroppedAtFullSpeedTheLeanSettles()
        {
            var f = new Follow { x = 0.6f, v = 8 };
            float most = 0;
            for (int i = 0; i < 60; i++) { f.Ease(0, 0.09f, Frame, 8, BoardFollow.Accel); most = Math.Max(most, f.x); }
            Assert.That(most, Is.LessThan(0.9), "8 rad/s is gone in a few frames");
            Assert.That(f.x, Is.EqualTo(0).Within(0.01));
        }

        [Test]
        public void TheEaseIsTheSameAtAnyFrameRate([Values(30, 144)] int fps)
        {
            Follow To(int rate)
            {
                var f = new Follow();
                for (int i = 0; i < rate / 6; i++) f.Ease(1, 0.09f, 1f / rate, 8, BoardFollow.Accel);
                return f;
            }
            Assert.That(To(fps).x, Is.EqualTo(To(60).x).Within(0.02));
        }
    }
}
