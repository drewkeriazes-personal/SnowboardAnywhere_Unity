using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The menu shot's conditions over the player's (TS Session.ts holdShotConditions, CONDITION_FIELDS, `shotCond ?? settings`).</summary>
    public class ShotHoldTests
    {
        static readonly ShotConditions Bluebird = new ShotConditions(Cover.Off, 11, 3, "powder", SnowDay.fresh, true, 40);

        static Game.UI.Settings Saved()
        {
            var s = Game.UI.Settings.TsDefaults();
            s["clouds"] = "storm"; s["timeOfDay"] = 16.0; s["month"] = 12.0; s["newSnow"] = "dusting"; s["snowDay"] = "spring";
            s["valleyFog"] = false;
            return s;
        }

        [Test]
        public void TheHeldConditionsDrawOverTheSettings()
        {
            var l = SceneLook.Of(Saved(), new GameOptions(), null, Bluebird);
            Assert.AreEqual((SkyClock.Mode.Hour, (double?)11, 3, Cover.Off, true, SnowDay.fresh, 1.0),
                (l.Clock, l.Hour, l.Month, l.Cover, l.ValleyFog, l.Day, l.NewSnow));
            var none = SceneLook.Of(Saved(), new GameOptions(), null);
            Assert.AreEqual((SkyClock.Mode.Hour, (double?)16, 12, Cover.Storm, false, SnowDay.spring, 0.25),
                (none.Clock, none.Hour, none.Month, none.Cover, none.ValleyFog, none.Day, none.NewSnow), "nothing held: the player's");
            var pack = SceneLook.Of(Saved(), new GameOptions(), null, ShotConditions.Default);
            Assert.AreEqual((SkyClock.Mode.Pack, (double?)null, Cover.Few), (pack.Clock, pack.Hour, pack.Cover), "a shot on the pack's sun");
        }

        [Test]
        public void TheShotsWeatherWinsOverTheCommandLineButValleyFogStillForces()
        {
            var o = GameOptions.Parse(new[] { "-weather", "storm", "-valleyfog" });
            var l = SceneLook.Of(Saved(), o, null, ShotConditions.Default);
            Assert.AreEqual((Cover.Few, true), (l.Cover, l.ValleyFog), "TS currentWeather: shotCond.clouds first; ?valleyfog forces it on");
            Assert.AreEqual(7.0, SceneLook.Of(Saved(), o, 7, Bluebird).Hour, "a replay's hour over everything (not in the menu)");
        }

        [Test]
        public void HoldingKeepsTheCoverItReplacesAndHandsItBack()
        {
            var hold = new ShotHold();
            Assert.AreEqual(1.0, hold.Hold(Bluebird, 0.3), "the shot's powder drawn");
            Assert.AreSame(Bluebird, hold.Held);
            Assert.IsNull(hold.Hold(ShotConditions.Default, 1.0), "held already: nothing changes");
            Assert.AreSame(Bluebird, hold.Held);
            Assert.AreEqual(0.3, hold.Release(), "the player's cover from before the first hold");
            Assert.IsNull(hold.Held);
            Assert.IsNull(hold.Release(), "not held: nothing to hand back");
        }

        [Test]
        public void PickingAConditionEndsTheHold()
        {
            var hold = new ShotHold();
            hold.Hold(Bluebird, 0.3);
            Assert.IsNull(hold.Picked("fov"), "not a condition");
            Assert.AreSame(Bluebird, hold.Held);
            Assert.AreEqual(0.3, hold.Picked("month"), "the player's cover back");
            Assert.IsNull(hold.Held);
            Assert.IsNull(hold.Picked("clouds"), "ended already");

            foreach (string f in ShotConditions.Fields)
            {
                hold.Hold(Bluebird, 0.6);
                Assert.AreEqual(f == "newSnow" ? (double?)null : 0.6, hold.Picked(f), f + ": New snow sets its own cover");
                Assert.IsNull(hold.Held, f);
            }
            hold.Hold(Bluebird, 0.6);
            Assert.AreEqual(0.6, hold.Picked("reset"));
            Assert.AreEqual(1.0, hold.Hold(Bluebird, 0.25), "the next menu visit holds again");
            Assert.AreEqual(0.25, hold.Release());
        }
    }
}
