using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>What a landing gets said about it, by riders the sim lands.</summary>
    public sealed class LandingTextTests
    {
        const double Deg = Math.PI / 180;

        /// <summary>the last toast of a landing `up` m down onto the flat, turned `spin` and `flip` degrees</summary>
        static string Said(double up, double spin = 0, double flip = 0, bool soak = false, bool metric = false,
            JumpMode mode = JumpMode.Real, Discipline on = Discipline.Board, double tip = 0, double late = double.PositiveInfinity)
        {
            var r = new Rider(new PlaneGround(0), null) { PressMode = PressMode.Off, JumpMode = mode, Discipline = on };
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateNever);
            r.Z = up; r.Vy = 8; r.Heading = r.Spin = spin * Deg; r.Flip = flip * Deg;
            var said = new List<string>();
            _ = new LandingText(r, () => metric, (text, ms) => { Assert.That(ms, Is.EqualTo(HudText.TrickMs)); said.Add(text); });
            r.Update(Plane.DT, new Input { Squat = soak });
            r.Rail.TipOff = tip; // once he is under way: moved by hand, he is off the rail
            bool down = false;
            r.Landed += _ => down = true;
            for (int i = 0; i < 600 && !down; i++) r.Update(Plane.DT, new Input { Squat = soak || r.AirTime > late });
            Assert.That(down, "landed");
            return said.Count > 0 ? said[said.Count - 1] : null;
        }

        [Test]
        public void ATrickSaysWhatWasWrongWithIt()
        {
            Assert.That(Said(1.5, 365), Is.EqualTo("Backside 360"));
            Assert.That(Said(1.5, 320), Is.EqualTo("Backside 360, sketchy: under-rotated 40 degrees"));
            Assert.That(Said(1.5, -400), Is.EqualTo("Frontside 360, sketchy: over-rotated 40 degrees"));
            Assert.That(Said(2, 0, 315), Is.EqualTo("Front flip, sketchy: flip 45 degrees short"));
            Assert.That(Said(2, 0, 405), Is.EqualTo("Front flip, sketchy: flip 45 degrees past"));
        }

        [Test]
        public void ALandingWithNoTrickSaysItOnlyWhenItWentWrong()
        {
            Assert.That(Said(1.5), Is.Null);
            Assert.That(Said(2.5), Does.Match("^Sketchy: landed flat at 1[56] mph$"));
            Assert.That(Said(2.5, soak: true), Is.Null);
            Assert.That(Said(1, tip: Grind.SketchyAt), Is.Null, "the rail has said it");
        }

        [Test]
        public void AFallSaysWhy()
        {
            Assert.That(Said(3), Does.Match("^Landed flat at 1[67] mph$"));
            Assert.That(Said(3, metric: true), Does.Match("^Landed flat at 2[78] km/h$"));
            Assert.That(Said(5, late: 0.98), Does.Match("^Late grab, landed flat at 2[12] mph$"));
            Assert.That(Said(2, 110), Is.EqualTo("Under-rotated 70 degrees, caught your heel edge"));
            Assert.That(Said(2, -110), Is.EqualTo("Under-rotated 70 degrees, caught your toe edge"));
            Assert.That(Said(2, 110, on: Discipline.Ski), Is.EqualTo("Under-rotated 70 degrees, caught an edge"));
            Assert.That(Said(2, 0, 270), Is.EqualTo("Flip 90 degrees short"));
            Assert.That(Said(2, 0, 180), Is.EqualTo("Board over your head"));
            Assert.That(Said(1, tip: Grind.FallAt), Is.EqualTo("Tipped off the rail"));
        }

        [Test]
        public void ArcadeNamesTheTrickAlone()
        {
            Assert.That(Said(1.5, 320, mode: JumpMode.Arcade), Is.EqualTo("Backside 360"));
            Assert.That(Said(3, mode: JumpMode.Arcade), Is.Null);
        }

        /// <summary>up again after a slam, the next fall is its own</summary>
        [Test]
        public void ALaterFallIsNotTheLandings()
        {
            var r = new Rider(new PlaneGround(0), null) { PressMode = PressMode.Off };
            r.Reset(0, 0, 0);
            r.LeaveSnow(Tuning.LateNever);
            r.Z = 3; r.Vy = 8;
            string said = null;
            _ = new LandingText(r, () => false, (text, _) => said = text);
            for (int i = 0; i < 600 && said == null; i++) r.Update(Plane.DT, new Input());
            Assert.That(said, Does.StartWith("Landed flat"));
            for (int i = 0; i < 20 * 120 && r.Crashed > 0; i++) r.Update(Plane.DT, new Input());
            Assert.That(r.Crashed, Is.LessThanOrEqualTo(0), "up again");
            said = null;
            r.Crash(1.3);
            Assert.That(said, Is.Null, "nothing known, nothing said");
        }

        [Test]
        public void TheRunCardHasTheRowOnlyWhenThereWereSome()
        {
            RunCardFields Card(int rough, LandingFault habit) => HudText.RunCard(new RunSummary
            {
                names = new List<string>(), day = new DayTotals(), roughLandings = rough, habit = habit,
            }, false);
            string Row(int rough, LandingFault habit) => Card(rough, habit).rows.Where(r => r.k == "Rough landings").Select(r => r.v).SingleOrDefault();
            Assert.That(Row(0, LandingFault.None), Is.Null);
            Assert.That(Row(3, LandingFault.UnderRotated), Is.EqualTo("3, mostly under-rotated"));
            Assert.That(Row(1, LandingFault.Hard), Is.EqualTo("1, too hard"));
        }

        [Test]
        public void TheReplaysHeadSaysIt()
        {
            Assert.That(ReplayBarText.Head(true, 1), Is.EqualTo("<b>REPLAY ▶ 1x</b>"));
            Assert.That(ReplayBarText.Head(true, 1, "Under-rotated 40 degrees"),
                Is.EqualTo("<b>REPLAY ▶ 1x</b> · Under-rotated 40 degrees"));
        }
    }
}
