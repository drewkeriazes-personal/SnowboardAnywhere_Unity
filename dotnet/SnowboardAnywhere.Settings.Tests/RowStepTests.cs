using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The step rules the settings screen and the pause menu share (RowStep), each screen's TS rule kept.</summary>
    public class RowStepTests
    {
        static Game.UI.Settings S() => Game.UI.Settings.Defaults();
        static Row R(string id) => SettingsRows.ById(id);

        static object Step(Row r, Game.UI.Settings s, int d, StepRule rule) =>
            RowStep.TryStep(r, s, d, rule, out var next) ? next : "no change";

        [Test]
        public void ToggleSetsByDirectionUnderAdjustAndFlipsOtherwise()
        {
            var s = S(); // invertSteer is off
            Assert.AreEqual(true, Step(R("invertSteer"), s, 1, StepRule.Adjust));
            Assert.AreEqual(false, Step(R("invertSteer"), s, -1, StepRule.Adjust), "Adjust writes even when it is already so");
            Assert.AreEqual(true, Step(R("invertSteer"), s, -1, StepRule.Nudge), "the pause menu flips either way");
            Assert.AreEqual(true, Step(R("invertSteer"), s, 1, StepRule.Cycle));
        }

        [Test]
        public void OptionsStopAtTheEndsExceptCycle()
        {
            var s = S();
            s["newSnow"] = "powder"; // the last
            Assert.AreEqual("no change", Step(R("newSnow"), s, 1, StepRule.Adjust));
            Assert.AreEqual("no change", Step(R("newSnow"), s, 1, StepRule.Nudge));
            Assert.AreEqual("none", Step(R("newSnow"), s, 1, StepRule.Cycle), "round to the first");
            Assert.AreEqual("6in", Step(R("newSnow"), s, -1, StepRule.Nudge));
            s["newSnow"] = "none";
            Assert.AreEqual("no change", Step(R("newSnow"), s, -1, StepRule.Adjust));
            Assert.AreEqual("dusting", Step(R("newSnow"), s, 1, StepRule.Adjust));
        }

        [Test]
        public void ValueOffTheListGoesToAnEndByRule()
        {
            var s = S();
            s["timeOfDay"] = 12.0; // a saved hour the list does not have
            Assert.AreEqual("pack", Step(R("timeOfDay"), s, 1, StepRule.Adjust));
            Assert.AreEqual(SettingsRows.Night, Step(R("timeOfDay"), s, -1, StepRule.Adjust), "Settings: left goes to the last");
            Assert.AreEqual("pack", Step(R("timeOfDay"), s, -1, StepRule.Nudge), "the pause menu: left lands on the first");
            Assert.AreEqual("pack", Step(R("timeOfDay"), s, 1, StepRule.Nudge));
            Assert.AreEqual("pack", Step(R("timeOfDay"), s, 1, StepRule.Cycle));
        }

        [Test]
        public void SliderStepsClampsAndRoundsUnderAdjustOnly()
        {
            var s = S();
            s["fpShake"] = 0.1;
            Assert.AreEqual(0.15, Step(R("fpShake"), s, 1, StepRule.Adjust), "no float noise: 0.15, not 0.15000000000000002");
            s["fpShake"] = 0.98;
            Assert.AreEqual(1.0, Step(R("fpShake"), s, 1, StepRule.Adjust), "clamped to the max");
            s["fpShake"] = 1.0;
            Assert.AreEqual("no change", Step(R("fpShake"), s, 1, StepRule.Adjust), "already at the max");
            s["fpShake"] = "junk";
            Assert.AreEqual(0.05, Step(R("fpShake"), s, 1, StepRule.Adjust), "a value that is not a number counts as 0");
            Assert.AreEqual("no change", Step(R("fpShake"), s, 1, StepRule.Nudge));
            Assert.AreEqual("no change", Step(R("fpShake"), s, 1, StepRule.Cycle));
        }

        [Test]
        public void DraggedSliderSnapsToItsStep()
        {
            Assert.AreEqual(0.35, RowStep.Snap(R("fpShake"), 0.3612f));
            Assert.AreEqual(72.0, RowStep.Snap(R("fov"), 71.6f));
        }

        [Test]
        public void RowsWithoutAValueOrOptionsDoNotStep()
        {
            var s = S();
            var action = SettingsRows.All.First(r => r.kind == RowKind.action);
            Assert.AreEqual("no change", Step(action, s, 1, StepRule.Adjust));
            var empty = SettingsRows.ById("launcherBrowser");
            Assert.AreEqual(0, empty.opts(s).Length);
            Assert.AreEqual("no change", Step(empty, s, 1, StepRule.Cycle), "no options: nothing, not a divide by zero");
            Assert.AreEqual("no change", Step(empty, s, -1, StepRule.Adjust));
        }

        /// <summary>
        /// Settings' A writes even when the wrap lands on the same value and the pause menu's does not; they only differ
        /// for a row with one option, so one a player can reach is off (greyed, with the reason) on whichever body it is.
        /// </summary>
        [Test]
        public void EveryShownOptionRowHasAtLeastTwoOptionsOrIsOff()
        {
            var changed = S();
            changed["outfit"] = new System.Collections.Generic.Dictionary<string, object> { ["jacket"] = "#000000" };
            var original = S();
            original.obj("outfit")["model"] = "original";
            foreach (var s in new[] { S(), changed, original })
                foreach (var r in SettingsRows.All.Where(r => r.opts != null && !SettingsRows.CatHidden(SettingsRows.CatOf(r))))
                    Assert.AreEqual(r.opts(s).Length < 2 || r.id == "outfit.face" && s == original, r.off?.Invoke(s) != null, r.id);
        }

        /// <summary>v4's fits are one each, and its hats and mitts are what its file carries: a row left with one is greyed</summary>
        [Test]
        public void APieceWithOneChoiceIsOffAndSaysWhereTheOthersAre()
        {
            var was = RiderPieces.ModelVariants;
            try
            {
                var s = S();
                string[] Off() => new[] { "head", "hands", "top", "bottom" }
                    .Where(k => R("outfit." + k).off(s) is string why && why.Contains("Original")).ToArray();
                RiderPieces.ModelVariants = _ => (true, true); // as the shipped file has
                Assert.AreEqual(new[] { "top", "bottom" }, Off());
                Assert.AreEqual("no change", Step(R("outfit.top"), s, 1, StepRule.Cycle));
                Assert.AreEqual("beanie", Step(R("outfit.head"), s, 1, StepRule.Cycle));
                RiderPieces.ModelVariants = _ => (false, false);
                Assert.AreEqual(new[] { "head", "hands", "top", "bottom" }, Off());
                s.obj("outfit")["model"] = "original";
                Assert.IsEmpty(Off(), "Original wears them all");
            }
            finally { RiderPieces.ModelVariants = was; }
        }
    }
}
