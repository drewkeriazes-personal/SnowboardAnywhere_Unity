using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// The prompt's strap rows against TS ui/ContextPrompt.ts: away from lifts the strap key's unstrap or strap in (with
    /// the stand still note and the sprint), nothing mid-strap, a refused strap's message instead; by a lift the unstrap
    /// beside the boarding row; and the strap rows with no lifts at all. The lift rows are LiftRideSessionTests'.
    /// </summary>
    public class ContextPromptTests
    {
        sealed class Flat : IGround
        {
            public double groundHeight(double x, double y, double z = double.NaN) => 0;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                o[0] = 0; o[1] = 0; o[2] = 1;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) { o[0] = 0; o[1] = 0; return o; }
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        static Rider Standing()
        {
            var r = new Rider(new Flat(), null);
            r.Reset(0, 0, 0, 0);
            r.OnGround = true;
            r.Speed = 0;
            return r;
        }

        static string Text(Rider r, LiftRide lr = null, string msg = "", bool pad = false, bool detached = false) =>
            ContextPrompt.Text(new ContextPromptState
            {
                Ride = lr, Rider = r, BoardMsg = msg, UsingPad = pad, Detached = detached, Metric = true,
                Key = a => $"[{a}]",
                PadKey = a => pad ? a == "board" ? "L3" : a == "lift" ? "Y" : "" : "",
                Keys = a => a == "board" ? "B" : a == "lift" ? "E" : "",
                LookKey = "[look]",
            });

        static string K(string label) => ContextPrompt.Key(label);

        [Test]
        public void AwayFromLiftsTheStrapKeyUnstraps()
        {
            var r = Standing();
            Assert.AreEqual($"{K("B")} unstrap", Text(r), "no lifts at all (Ride null): the strap rows still show");
            var lr = new LiftRide(new Flat(), null, null);
            Assert.AreEqual($"{K("B")} unstrap", Text(r, lr), "lifts, none near");
            Assert.AreEqual($"{K("L3")} unstrap", Text(r, pad: true), "the strap key's button on a pad");
            r.Speed = 5;
            Assert.AreEqual("", Text(r), "too fast to unstrap: nothing");
            Assert.AreEqual("", Text(Standing(), detached: true), "nothing in free fly");
        }

        [Test]
        public void OnFootItSaysStrapInAndSprint()
        {
            var r = Standing();
            r.IsOnFoot = true;
            Assert.AreEqual($"{K("B")} strap in   [grab] sprint", Text(r));
            r.Speed = 1;
            StringAssert.Contains("(stand still)", Text(r), "moving over 0.3 m/s");
            r.Speed = 0.3;
            StringAssert.DoesNotContain("(stand still)", Text(r));
        }

        [Test]
        public void MidStrapNothingAndAMessageWins()
        {
            var r = Standing();
            r.StrapState = StrapState.Off;
            Assert.AreEqual("", Text(r), "nothing while the straps come off");
            r.IsOnFoot = true;
            r.StrapState = StrapState.On;
            Assert.AreEqual("", Text(r), "nor while they go back on");
            Assert.AreEqual("slow down to unstrap", Text(Standing(), msg: "slow down to unstrap"), "a message replaces the row");
        }

        [Test]
        public void ByALiftTheUnstrapSitsUnderTheBoardingRow()
        {
            var r = Standing();
            var lr = new LiftRide(new Flat(), null, null)
            {
                nearby = new LiftLine { kind = LiftKind.chair }, nearbyDist = 12, canBoard = true,
            };
            lr.choices.Add(lr.nearby);
            Assert.AreEqual($"{Title("Lift")}\n[lift] ride up\n{K("B")} unstrap", Text(r, lr));
            Assert.AreEqual($"{Title("Lift")}\n[lift] ride up\nland first", Text(r, lr, "land first"), "the message, not the unstrap");
            r.IsOnFoot = true;
            Assert.AreEqual($"{Title("Lift")}\n[lift] strap in and ride up", Text(r, lr), "on foot: no unstrap row");
            lr.canBoard = false;
            Assert.AreEqual($"{Title("Lift")}\nride to the lift<size=13><color=#FFFFFFB3> 12 m</color></size> then [lift]", Text(r, lr));
        }

        static string Title(string s) => $"<size=20><b><noparse>{s}</noparse></b></size>";
    }
}
