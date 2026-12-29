using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>Settings > Graphics > Display over a stand-in window that, as Unity's, changes a frame after it is asked.</summary>
    public sealed class GameDisplayTests
    {
        sealed class Window : IGameWindow
        {
            DisplayState? _next;
            public DisplayState Now { get; set; } = new DisplayState(WindowMode.Borderless, (2560, 1440));
            public (int wide, int high) Desktop { get; set; } = (2560, 1440);
            public IEnumerable<(int wide, int high)> Sizes { get; } = new[]
                { (640, 480), (800, 600), (1280, 720), (1280, 1024), (1920, 1080), (1920, 1080), (1600, 900), (2560, 1440) };
            public bool CanTakeOver { get; set; } = true;
            public void Set(DisplayState s) => _next = s;
            public void Frame() { Now = _next ?? Now; _next = null; }
        }

        Window _w;
        MemorySaveStore _saves;

        [SetUp]
        public void New() { _w = new Window(); _saves = new MemorySaveStore(); }

        GameDisplay Start() { var d = new GameDisplay(_w, _saves); _w.Frame(); return d; }

        void Run(GameDisplay d, double seconds)
        {
            for (int i = 0; i < seconds * 10; i++) { d.Tick(0.1); _w.Frame(); }
        }

        static DisplayState D(WindowMode m, int w, int h) => new DisplayState(m, (w, h));

        [Test]
        public void TheSizesAreTheMonitorsOnceEachInItsShape()
        {
            var d = Start();
            Assert.AreEqual(new[] { (1280, 720), (1600, 900), (1920, 1080), (2560, 1440) }, d.Sizes.ToArray());
            _w.Now = D(WindowMode.Windowed, 1433, 911);
            CollectionAssert.Contains(d.Sizes, (1433, 911), "a dragged window's own size shows too");
        }

        [Test]
        public void AWindowIsSmallerThanTheScreenAndTheOthersFillIt()
        {
            var d = Start();
            d.Pick(WindowMode.Windowed);
            Assert.AreEqual(D(WindowMode.Windowed, 1920, 1080), d.Now, "at once, before the window has changed");
            Run(d, 1);
            Assert.AreEqual(D(WindowMode.Windowed, 1920, 1080), _w.Now);
            d.Pick((1280, 720));
            Run(d, 1);
            Assert.AreEqual(D(WindowMode.Windowed, 1280, 720), _w.Now);
            d.Pick(WindowMode.Borderless);
            Run(d, 1);
            Assert.AreEqual(D(WindowMode.Borderless, 2560, 1440), _w.Now);
        }

        [Test]
        public void TheChoiceComesBackOnTheNextStart()
        {
            var d = Start();
            d.Pick(WindowMode.Windowed);
            d.Pick((1600, 900));
            Run(d, 2);
            Assert.AreEqual("windowed 1600x900", _saves.getItem(GameDisplay.Key));
            _w.Now = D(WindowMode.Windowed, 1280, 720); // another build's run left Unity's own state here
            Start();
            Assert.AreEqual(D(WindowMode.Windowed, 1600, 900), _w.Now);
        }

        [Test]
        public void WithNothingSavedItFillsTheScreenWhateverUnityKept()
        {
            _w.Now = D(WindowMode.Windowed, 1280, 720);
            Start();
            Assert.AreEqual(D(WindowMode.Borderless, 2560, 1440), _w.Now);
        }

        [Test]
        public void ADraggedWindowIsSavedOnceItHoldsStill()
        {
            var d = Start();
            _w.Now = D(WindowMode.Windowed, 1500, 800);
            Run(d, 0.5);
            Assert.IsNull(_saves.getItem(GameDisplay.Key), "still dragging");
            Run(d, 1);
            Assert.AreEqual("windowed 1500x800", _saves.getItem(GameDisplay.Key));
        }

        [Test]
        public void FullScreenGoesBackUnlessKept()
        {
            var d = Start();
            d.Pick(WindowMode.Windowed);
            Run(d, 2);
            d.Pick(WindowMode.Full);
            Assert.AreEqual(GameDisplay.KeepFor, d.KeepLeft);
            Run(d, 5);
            Assert.AreEqual(WindowMode.Full, _w.Now.Mode);
            Assert.AreEqual("windowed 1920x1080", _saves.getItem(GameDisplay.Key), "not saved while it waits");
            Run(d, 6);
            Assert.AreEqual((D(WindowMode.Windowed, 1920, 1080), 0.0), (_w.Now, d.KeepLeft));

            d.Pick(WindowMode.Full);
            Run(d, 1);
            d.Keep();
            Run(d, 11);
            Assert.AreEqual(D(WindowMode.Full, 2560, 1440), _w.Now);
            Assert.AreEqual("full", _saves.getItem(GameDisplay.Key));
        }

        [Test]
        public void FullScreenThatWindowsTakesBackIsStillTheChoice()
        {
            _saves.setItem(GameDisplay.Key, "full");
            var d = Start();
            _w.Now = D(WindowMode.Borderless, 2560, 1440);
            Run(d, 3);
            Assert.AreEqual((WindowMode.Borderless, "full"), (d.Now.Mode, _saves.getItem(GameDisplay.Key)));
            _w.Now = D(WindowMode.Windowed, 1280, 720); // Alt+Enter
            Run(d, 3);
            Assert.AreEqual("windowed 1280x720", _saves.getItem(GameDisplay.Key));
        }

        [TestCase("windowed 5120x2880", WindowMode.Windowed)]
        [TestCase("full 1111x777", WindowMode.Full)]
        [TestCase("sideways", WindowMode.Borderless)]
        [TestCase("borderless 0x-4", WindowMode.Borderless)]
        public void ASavedChoiceThisMonitorCannotShowIsTheDesktops(string saved, WindowMode mode)
        {
            _saves.setItem(GameDisplay.Key, saved);
            Start();
            Assert.AreEqual(new DisplayState(mode, (2560, 1440)), _w.Now);
        }

        [Test]
        public void OffWindowsThereIsNoFullScreen()
        {
            _w.CanTakeOver = false;
            _saves.setItem(GameDisplay.Key, "full");
            Assert.AreEqual(new[] { WindowMode.Windowed, WindowMode.Borderless }, Start().Modes.ToArray());
            Assert.AreEqual(WindowMode.Borderless, _w.Now.Mode);
        }

        [Test]
        public void ARunThatIsNotThePlayersKeepsItsWindow()
        {
            _w.Now = D(WindowMode.Windowed, 1280, 720);
            var d = new GameDisplay(_w, null);
            Run(d, 2);
            Assert.AreEqual(D(WindowMode.Windowed, 1280, 720), _w.Now);
        }

        [Test]
        public void TheRowsReadAndChangeTheWindow()
        {
            var d = Start();
            var s = Game.UI.Settings.Defaults();
            s.Display = d;
            Row mode = SettingsRows.ById("displayMode"), size = SettingsRows.ById("screenSize");
            Assert.AreEqual(("borderless", "2560x1440"), (mode.get(s), size.get(s)));
            mode.set(s, "windowed");
            size.set(s, "1280x720");
            Assert.AreEqual(D(WindowMode.Windowed, 1280, 720), d.Now);
            Assert.AreEqual("1280 x 720", SettingsRows.ValueText(size, s, size.get(s)));
            mode.set(s, "nonsense");
            size.set(s, "nonsense");
            Assert.AreEqual(D(WindowMode.Windowed, 1280, 720), d.Now);
        }
    }
}
