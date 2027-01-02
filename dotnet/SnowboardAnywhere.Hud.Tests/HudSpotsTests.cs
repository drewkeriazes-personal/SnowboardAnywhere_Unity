using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>the song's name and the messages lie clear of each other and of the dial, the minimap and the height's lines</summary>
    public sealed class HudSpotsTests
    {
        static string Uss()
        {
            var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (!Directory.Exists(Path.Combine(d.FullName, "unity"))) d = d.Parent;
            return File.ReadAllText(Path.Combine(d.FullName, "unity/Assets/Game/UI/Hud/Resources/SnowboardAnywhere/Hud.uss"));
        }

        /// <summary>a length (px) of the first rule for `selector`</summary>
        static float Px(string uss, string selector, string property)
        {
            var rule = Regex.Match(uss, $@"(^|\n){Regex.Escape(selector)} \{{([^}}]*)\}}");
            Assert.That(rule.Success, selector);
            var m = Regex.Match(rule.Groups[2].Value, $@"(^|[\s;]){property}: (-?[\d.]+)px");
            Assert.That(m.Success, $"{selector} {property}");
            return float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        // 1080p at UI scale 1 and 1.5, a 720p window at both, and a wide screen
        [TestCase(1920f)]
        [TestCase(1280f)]
        [TestCase(853f)]
        [TestCase(3440f)]
        public void NothingLiesOnAnother(float wide)
        {
            float message = HudSpots.MessageWide(wide) / 2, song = HudSpots.Margin + HudSpots.SongWide(wide);
            Assert.That(HudSpots.SongWide(wide), Is.GreaterThan(150), "room for a name");
            Assert.That(message * 2, Is.GreaterThan(300), "a trick on one line");
            Assert.That(song, Is.LessThan(wide / 2 - message), "left of a message");
            Assert.That(song, Is.LessThan(wide / 2 - HudSpots.DialHalf), "left of the dial");
            Assert.That(wide / 2 + message, Is.LessThan(wide - HudSpots.MapFromRight), "a message left of the minimap");
        }

        [Test]
        public void TheSongStandsOverTheHeightsLinesAndTheReplaysBar([Range(0, 5)] int lines)
        {
            float text = lines * HudSpots.LineHigh + HudSpots.Margin;
            Assert.That(HudSpots.SongBottom(lines, false), Is.GreaterThanOrEqualTo(text).And.LessThan(text + 20));
            Assert.That(HudSpots.SongBottom(lines, true), Is.GreaterThanOrEqualTo(110));
            Assert.That(HudSpots.SongBottom(lines, false, snow: true), Is.EqualTo(HudSpots.SongBottom(lines, false) + HudSpots.SnowHigh));
        }

        [Test]
        public void TheStyleSheetHasTheSameSizes()
        {
            string uss = Uss();
            Assert.That(Px(uss, "#toast", "bottom"), Is.EqualTo(HudSpots.MessageBottom).And.GreaterThan(RideGaugeState.Top));
            Assert.That(Px(uss, "#speed", "width"), Is.EqualTo(2 * HudSpots.DialHalf));
            Assert.That(Px(uss, "#speed", "bottom") + Px(uss, "#speed #gauge", "height"), Is.LessThanOrEqualTo(RideGaugeState.Top + 2));
            Assert.That(Px(uss, "#minimap", "width") + Px(uss, "#minimap", "right"), Is.EqualTo(HudSpots.MapFromRight));
            Assert.That(Px(uss, "#hud", "bottom"), Is.EqualTo(HudSpots.Margin));
            Assert.That(Px(uss, "#hud-root.snow-shown #hud", "bottom"), Is.EqualTo(HudSpots.Margin + HudSpots.SnowHigh));
            Assert.That(Px(uss, "#snow", "bottom") + Px(uss, "#snow #words", "height") + Px(uss, "#snow #dial", "height"),
                Is.LessThanOrEqualTo(HudSpots.Margin + HudSpots.SnowHigh), "the height's text stands clear over the snow");
            Assert.That(Px(uss, "#hud Label", "height"), Is.EqualTo(HudSpots.LineHigh));
            Assert.That(Px(uss, "#hud-root.viewer #speed", "bottom"), Is.EqualTo(HudSpots.OverBar));
        }
    }
}
