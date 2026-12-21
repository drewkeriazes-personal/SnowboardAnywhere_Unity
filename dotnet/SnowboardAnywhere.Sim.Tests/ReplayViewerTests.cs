using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The replay viewer's clock and keys (TS states/ReplayState.ts) over a recording of 0 to 60 s.</summary>
    public sealed class ReplayViewerTests
    {
        static Replay Recording(double seconds = 60)
        {
            var r = new Replay();
            for (double t = 0; t <= seconds + 1e-9; t += 0.05) r.samples.Add(new ReplaySample { t = t, f = 1 });
            return r;
        }

        static ReplayViewer Opened(Replay r, double? hour = null)
        {
            var v = new ReplayViewer();
            v.Open(r, hour);
            return v;
        }

        [Test]
        public void OpensThirtySecondsBeforeTheEnd()
        {
            var v = Opened(Recording(), 15);
            Assert.AreEqual(30, v.Time, 1e-9);
            Assert.True(v.Playing);
            Assert.AreEqual(1, v.Speed);
            Assert.AreEqual(ReplayCamera.Follow, v.Camera);
            Assert.AreEqual(15, v.Hour);
            Assert.AreEqual(0, Opened(Recording(10)).Time, 1e-9, "a short recording opens at its start");
            Assert.AreEqual(ReplayViewer.DefaultHour, Opened(Recording()).Hour, "no hour set: noon");
        }

        [Test]
        public void PlaysAtItsSpeed()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 1, default);
            Assert.AreEqual(31, v.Time, 1e-9);
            v.Frame(r, 0, new ReplayKeys { Faster = true });
            v.Frame(r, 1, default);
            Assert.AreEqual(33, v.Time, 1e-9, "2x");
            v.Frame(r, 0, new ReplayKeys { Faster = true });
            Assert.AreEqual(2, v.Speed, "2x is the fastest");
            for (int i = 0; i < 5; i++) v.Frame(r, 0, new ReplayKeys { Slower = true });
            Assert.AreEqual(0.25, v.Speed, "0.25x is the slowest");
        }

        [Test]
        public void BothSpeedKeysInOneFrameSlowDown()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 0, new ReplayKeys { Faster = true, Slower = true });
            Assert.AreEqual(0.5, v.Speed, "each from the speed before the frame, Slower last");
        }

        [Test]
        public void ScrubWinsOverPlay()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 1, new ReplayKeys { Scrub = -1 });
            Assert.AreEqual(25, v.Time, 1e-9, "5 s back per second held, not played forward");
            v.Frame(r, 0, new ReplayKeys { PlayPause = true });
            v.Frame(r, 1, new ReplayKeys { Scrub = 1 });
            Assert.AreEqual(30, v.Time, 1e-9, "paused, the scrub still moves");
        }

        [Test]
        public void ClampsToTheRecording()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 100, default);
            Assert.AreEqual(60, v.Time, 1e-9);
            Assert.False(v.Playing, "the end stops it");
            v.Frame(r, 100, new ReplayKeys { Scrub = -1 });
            Assert.AreEqual(0, v.Time, 1e-9, "never before the start");
            r.samples.RemoveRange(0, 200); // the recording trimmed under the viewer
            v.Frame(r, 0, default);
            Assert.AreEqual(r.start, v.Time, 1e-9);
        }

        [Test]
        public void PlayAtTheEndStartsOver()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 100, default);
            v.Frame(r, 0, new ReplayKeys { PlayPause = true });
            Assert.AreEqual(0, v.Time, 1e-9);
            Assert.True(v.Playing);
        }

        [Test]
        public void CamerasCycle()
        {
            var r = Recording();
            var v = Opened(r);
            Assert.AreEqual(ReplayChange.Camera, v.Frame(r, 0, new ReplayKeys { NextCamera = true }));
            Assert.AreEqual(ReplayCamera.Trackside, v.Camera);
            v.Frame(r, 0, new ReplayKeys { NextCamera = true });
            Assert.AreEqual(ReplayCamera.Free, v.Camera);
            v.Frame(r, 0, new ReplayKeys { NextCamera = true });
            Assert.AreEqual(ReplayCamera.Follow, v.Camera);
        }

        [Test]
        public void CleanZoomAndPhoto()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 0, new ReplayKeys { Clean = true });
            Assert.True(v.Clean);
            for (int i = 0; i < 9; i++) v.Frame(r, 0, new ReplayKeys { ZoomIn = true });
            Assert.AreEqual(35, v.PhotoFov, "5 deg a press, 35 at most");
            for (int i = 0; i < 20; i++) v.Frame(r, 0, new ReplayKeys { ZoomOut = true });
            Assert.AreEqual(-35, v.PhotoFov);
            Assert.AreEqual(ReplayChange.Photo, v.Frame(r, 0, new ReplayKeys { Photo = true }));
            v.Close();
            Assert.False(v.Clean, "closing ends the clean view");
            v.Open(r, null);
            Assert.AreEqual(0, v.PhotoFov, "opening resets the zoom");
        }

        [Test]
        public void TheHourMovesInHalfHoursBetweenSixAndTwenty()
        {
            var r = Recording();
            var v = Opened(r, 19.5);
            Assert.AreEqual(ReplayChange.Hour, v.Frame(r, 0, new ReplayKeys { Later = true }));
            Assert.AreEqual(20, v.Hour);
            v.Frame(r, 0, new ReplayKeys { Later = true });
            Assert.AreEqual(20, v.Hour, "20 at the latest");
            v.Frame(r, 0, new ReplayKeys { Earlier = true });
            Assert.AreEqual(19.5, v.Hour);
            v.Frame(r, 0, new ReplayKeys { Earlier = true, Later = true });
            Assert.AreEqual(20, v.Hour, "both: later (TS reads the held . key)");
            var early = Opened(r, 6);
            early.Frame(r, 0, new ReplayKeys { Earlier = true });
            Assert.AreEqual(6, early.Hour, "6 at the earliest");
        }

        [Test]
        public void BlockedInTsOrder()
        {
            Assert.AreEqual("not during Outrun", ReplayViewer.Blocked(true, true, true, 0));
            Assert.AreEqual("not on a lift", ReplayViewer.Blocked(false, true, true, 0));
            Assert.AreEqual("strap in first", ReplayViewer.Blocked(false, false, true, 0));
            Assert.AreEqual("ride a little first", ReplayViewer.Blocked(false, false, false, 20));
            Assert.IsNull(ReplayViewer.Blocked(false, false, false, 21));
        }

        [Test]
        public void IAndOMarkTheTakeAtTheViewersTime()
        {
            var r = Recording();
            var v = Opened(r);
            Assert.That((v.TakeIn, v.TakeOut, v.TakeSpan), Is.EqualTo(((double?)null, (double?)null, ((double, double)?)null)));
            v.Frame(r, 0, new ReplayKeys { MarkIn = true });
            Assert.AreEqual(30, v.TakeIn.Value, 1e-9, "the in at the viewer's time");
            Assert.Null(v.TakeSpan, "no out yet");
            v.Frame(r, 2, new ReplayKeys { MarkIn = true });
            Assert.AreEqual(32, v.TakeIn.Value, 1e-9, "a second I moves the in, after the clock steps");
            v.Frame(r, 3, new ReplayKeys { MarkOut = true });
            Assert.That(v.TakeSpan.Value.From, Is.EqualTo(32).Within(1e-9));
            Assert.That(v.TakeSpan.Value.To, Is.EqualTo(35).Within(1e-9));
        }

        [Test]
        public void ATakeUnderASecondOrMarkedBackwardsIsRefused()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 0, new ReplayKeys { MarkIn = true });
            v.Frame(r, 0.5, new ReplayKeys { MarkOut = true });
            Assert.Null(v.TakeSpan, "half a second");
            v.Frame(r, 0.5, new ReplayKeys { MarkOut = true });
            Assert.NotNull(v.TakeSpan, "a second exactly");
            v.Frame(r, 5, new ReplayKeys { MarkIn = true });
            Assert.Null(v.TakeSpan, "the out before the in: refused, not swapped");
        }

        [Test]
        public void TheMarksOutliveClosingTheViewer()
        {
            var r = Recording();
            var v = Opened(r);
            v.Frame(r, 0, new ReplayKeys { MarkIn = true });
            v.Frame(r, 4, new ReplayKeys { MarkOut = true });
            v.Close();
            v.Open(r, null);
            Assert.That(v.TakeSpan.Value.To - v.TakeSpan.Value.From, Is.EqualTo(4).Within(1e-9));
        }

        [Test]
        public void LAsksForTheSave()
        {
            var r = Recording();
            var v = Opened(r);
            Assert.AreEqual(ReplayChange.SaveTake, v.Frame(r, 0, new ReplayKeys { SaveTake = true }));
            Assert.AreEqual(ReplayChange.None, v.Frame(r, 0, default));
        }
    }
}
