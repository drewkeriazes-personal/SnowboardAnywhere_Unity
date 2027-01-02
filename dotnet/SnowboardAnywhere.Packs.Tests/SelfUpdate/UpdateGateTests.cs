using System;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Packs.Tests.SelfUpdate
{
    /// <summary>Which starts may look for an update, and that the player's own command line survives one.</summary>
    public class UpdateGateTests
    {
        static bool Allows(string line, bool release = true, bool driven = false, string userDir = null) =>
            UpdateGate.Allows(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), release, driven, userDir);

        [TestCase("")]
        [TestCase("-packs D:\\packs -pack vail")]
        [TestCase("--packs=D:\\packs -MUTE")]
        [TestCase("-screen-width 1280 -screen-fullscreen 0 -monitor 2 -popupwindow -force-d3d12")]
        public void APlayersStartLooks(string line) => Assert.That(Allows(line), Is.True);

        [TestCase("-noUpdate")]
        [TestCase("-perf out.json")]
        [TestCase("-packs D:\\packs -mute -quitAfter 20")]
        [TestCase("-get mount-bohemia")]
        [TestCase("-menuStill a.png")]
        [TestCase("-hudStill a.png")]
        [TestCase("-uiStill dir")]
        [TestCase("-mapStill dir")]
        [TestCase("-gearStill dir")]
        [TestCase("-pipeStills dir")]
        [TestCase("-fpStills dir")]
        [TestCase("-pumpStills dir")]
        [TestCase("-gaugeStills dir")]
        [TestCase("-yetiStills dir")]
        [TestCase("-loadFrames dir")]
        [TestCase("-logFile a.log")]
        [TestCase("-batchmode -nographics")]
        [TestCase("-updated 0.4.5")]
        [TestCase("-updateFailed held")]
        [TestCase("-an-option-added-tomorrow")]
        [TestCase("--perf=out.json")]
        public void AnAutomatedStartNeverLooks(string line) => Assert.That(Allows(line), Is.False);

        [Test]
        public void ADevelopersBuildTheEditorATestAndAToolNeverLook()
        {
            Assert.That(Allows("", release: false), Is.False);
            Assert.That(Allows("", driven: true), Is.False);
            Assert.That(Allows("", userDir: "C:\\temp\\user"), Is.False);
        }

        [Test, Platform("Win")]
        public void ThePlayersArgumentsReachTheRestartedGame()
        {
            var words = new[] { "-packs", "D:\\my packs\\", "", "a\"b", "c\\\\\"d", "\\\\PC\\packs",
                "tab\there", "-updateFailed", "it's \"held\"\\" };
            IntPtr read = CommandLineToArgvW("game.exe " + ProcessArgs.Join(words), out int count);
            var back = Enumerable.Range(1, count - 1).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(read, i * IntPtr.Size)));
            Assert.That(back, Is.EqualTo(words));
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CommandLineToArgvW(string line, out int count);
    }
}
