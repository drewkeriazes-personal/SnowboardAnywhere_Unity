using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What is kept of a session's inputs, cut back and cut out of it; its text, and the saves without one.</summary>
    public class RunLogTests
    {
        static readonly PlaneGround Hill = new PlaneGround(15);

        static TapedRide Rolling(double x = 0)
        {
            var r = new Rider(Hill, null);
            r.Surface.Groomed = 1;
            r.Reset(x, -20, 0);
            r.Vy = 8;
            return new TapedRide(r);
        }

        static void Weave(Input i, Rider r) => i.Steer = Math.Sin(r.Steps * Tuning.Step * 2) * 0.6;

        static int Steps(IEnumerable<RunPart> parts) => parts.Sum(p => p.Steps.Count);

        // ---- the clock and the parts

        [Test]
        public void ItsClockIsTheReplays()
        {
            var ride = Rolling().Ride(10, Weave);
            Assert.That(ride.Log.T, Is.EqualTo(ride.Path.t));
            Assert.That(Steps(ride.Log.Parts), Is.EqualTo(ride.R.Steps));
        }

        [Test]
        public void ARewindTakesBackWhatCameAfter()
        {
            var ride = Rolling().Ride(8, Weave);
            var rewind = new Rewind();
            ride.Path.overlay(ride.R, rewind.Frame(ride.Path, 1.5), Hill);
            Assert.That(rewind.Land(ride.Path, ride.R, Hill));
            ride.Log.Truncate(ride.Path.t);
            Assert.That(ride.Log.T, Is.EqualTo(ride.Path.t));
            Assert.That(Steps(ride.Log.Parts), Is.EqualTo((int)Math.Round(ride.Path.t / Tuning.Step)));
            ride.Ride(4, Weave);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(2), "the ride goes on in a part of its own");
            Assert.That(ride.Log.T, Is.EqualTo(ride.Path.t));
            var again = ride.Again(new Rider(Hill, null));
            Assert.That(again.Same, again.ToString());
        }

        [Test]
        public void ABreakStartsAPartThoughNothingShows()
        {
            var ride = Rolling().Ride(2, Weave);
            ride.Log.Break(); // the replay viewer closed: the edge he was easing to is not one of the things looked at
            ride.R.EdgeTarget = 0.4;
            ride.Ride(2, Weave);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(2));
            var again = ride.Again(new Rider(Hill, null));
            Assert.That(again.Same, again.ToString());
        }

        [Test]
        public void TwentyMinutesAreKept()
        {
            var ride = Rolling();
            for (int k = 0; k < 26; k++) { ride.R.Reset(0, -20, 0); ride.Ride(60); }
            double first = ride.Log.Parts[0].Start;
            Assert.That(ride.Log.T - first, Is.InRange(RunLog.Kept, RunLog.Kept + 130), "whole parts, so up to one more");
        }

        [Test]
        public void ACutStartsWhereHisStateIsKnownAndEndsWhereAsked()
        {
            var ride = Rolling().Ride(80, Weave);
            var cut = ride.Log.Cut(65, 70);
            Assert.That((cut.From, cut.Parts.Count, cut.Parts[0].Continues), Is.EqualTo((65.0, 1, true)));
            Assert.That(cut.Parts[0].Start, Is.EqualTo(60).Within(1e-6));
            Assert.That(cut.Parts[0].Start + cut.Parts[0].Steps.Count * Tuning.Step, Is.EqualTo(70).Within(1e-6));
            var again = Resim.Run(cut, new Rider(Hill, null), ride.Path.samples.Where(s => s.t <= 70).ToList());
            Assert.That(again.Same, again.ToString());
            Assert.That(ride.Log.Cut(500, 501).Parts, Is.Empty, "past the end there is nothing");
        }

        // ---- the text

        [Test]
        public void ATextReadsBackAsItWas()
        {
            var ride = Rolling().Ride(65, Weave);
            var cut = ride.Log.Cut(3, ride.Log.T);
            string text = cut.ToText();
            var back = RunRecording.Read(text);
            Assert.That((back.From, back.TuningId), Is.EqualTo((3.0, RunRecording.ThisTuning)));
            Assert.That(back.ToText(), Is.EqualTo(text));
            Assert.That(back.Parts.SelectMany(p => p.Steps), Is.EqualTo(cut.Parts.SelectMany(p => p.Steps)));
            TestContext.WriteLine($"{ride.Log.T:F0} s of turns: {text.Length / 1024.0:F1} KB");
        }

        [Test]
        public void ABrokenTextIsNoRun()
        {
            string text = Rolling().Ride(2, Weave).Log.Cut(0, 2).ToText();
            string half = text.Substring(0, text.Length / 8 * 4), zeros = Convert.ToBase64String(new byte[64]);
            foreach (string bad in new[] { null, "", "not base64!", "AAAA", zeros, half })
                Assert.That(RunRecording.Read(bad), Is.Null, bad);
        }

        // ---- the saves

        static readonly Course Straight = new Course
        {
            id = "straight", name = "Straight", length = 200, checkpoints = new double[] { 100 }, cum = new double[] { 0, 200 },
            points = new[] { new[] { 0, 0, Hill.groundHeight(0, 0) }, new[] { 0, 200, Hill.groundHeight(0, 200) } },
            start = new[] { 0, 0, Hill.groundHeight(0, 0) }, finish = new[] { 0, 200, Hill.groundHeight(0, 200) },
            dir = new double[] { 0, 1 },
        };

        static (TimeTrial trial, MemorySaveStore store, TapedRide ride) Raced()
        {
            var store = new MemorySaveStore();
            var ride = Rolling();
            var trial = new TimeTrial("plane", new List<Course> { Straight }, store) { Log = ride.Log };
            ride.R.OnStep += () => trial.step(ride.R, false);
            bool done = false;
            trial.onEvent = e => done |= e.kind == TrialEventKind.finish;
            for (int i = 0; i < 6000 && !done; i++)
            {
                double t = ride.Log.T;
                ride.Ride(1.0 / 60);
                trial.update(ride.R, ride.Log.T - t, false);
            }
            Assert.That(done, "over the finish");
            return (trial, store, ride);
        }

        [Test]
        public void ANewBestKeepsTheInputsItWasRiddenWith()
        {
            var (trial, _, _) = Raced();
            var best = trial.loadBest(Straight);
            var run = RunRecording.Read(best.run);
            Assert.That(run, Is.Not.Null);
            Assert.That(run.Parts[0].Start, Is.EqualTo(run.From), "from the line, not up to a minute before");
            var path = best.samples.Select(s => new GhostSample { t = s.t + run.From, x = s.x, y = s.y, z = s.z }).ToList();
            var again = Resim.Run(run, new Rider(Hill, null), path);
            Assert.That(again.Compared, Is.GreaterThan(50));
            Assert.That(again.Same, again.ToString());
        }

        [TestCase(null)]
        [TestCase("broken")]
        public void ABestWithNoInputsStillRaces(string run)
        {
            var (trial, store, _) = Raced();
            string key = "ghost:plane:straight:real";
            var saved = JObject.Parse(store.getItem(key));
            saved.Remove("run");
            if (run != null) saved["run"] = run;
            store.setItem(key, saved.ToString());
            Assert.That(trial.loadBest(Straight).run, Is.EqualTo(run));
            Assert.That(trial.loadGhost(Straight).hasGhost);
        }

        [Test]
        public void AMenuTakeKeepsItsInputsAndPlaysWithout()
        {
            var ride = Rolling().Ride(6, Weave);
            var take = AttractTake.Of(ride.Path, 2, 5, "plane", "board", "regular", null);
            Assert.That(take.ToJson(), Does.Not.Contain("\"run\""));
            take.run = ride.Log.Cut(2, 5).ToText();
            var back = AttractTake.parse(take.ToJson());
            Assert.That(back.run, Is.EqualTo(take.run));
            Assert.That(back.replay.samples.Count, Is.EqualTo(take.replay.samples.Count));
            take.run = null;
            Assert.That(AttractTake.parse(take.ToJson()).run, Is.Null);
        }
    }
}
