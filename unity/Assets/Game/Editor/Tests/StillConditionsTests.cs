using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>StillCapture's -quality and -newsnow: every pairing, the game's own settings at each, and what it refuses</summary>
    public sealed class StillConditionsTests
    {
        static readonly GameOptions Options = GameOptions.Parse(new string[0]);

        [Test]
        public void NeitherFlagIsTheUsualStill() =>
            Assert.That(StillConditions.Parse(null, null, Options), Is.EqualTo(new StillConditions[] { null }));

        [Test]
        public void EveryPairingQualityFirstAtTheGamesSettings()
        {
            var c = StillConditions.Parse("low,high", "none,powder", Options);
            Assert.That(c.Select(x => x.Suffix), Is.EqualTo(new[] { "-low-none", "-low-powder", "-high-none", "-high-powder" }));
            // Settings.ApplyQuality through SceneLook: Low 0.3 trees, 0.35 forest, no shadows; High all of them
            Assert.That((c[0].Trees, c[0].Forest, c[0].Shadows), Is.EqualTo((0.3f, 0.35f, false)));
            Assert.That((c[3].Trees, c[3].Forest, c[3].Shadows), Is.EqualTo((1f, 1f, true)));
            Assert.That((c[0].SnowCover, c[1].SnowCover), Is.EqualTo((0.0, 1.0)), "New snow none and powder");
        }

        [Test]
        public void AFlagLeftOutIsTheDefaultSetting()
        {
            var c = StillConditions.Parse(null, "powder", Options).Single();
            Assert.That((c.Quality, c.NewSnow), Is.EqualTo(("medium", "powder")));
        }

        [Test]
        public void AValueNotInTheListThrows()
        {
            Assert.Throws<ArgumentException>(() => StillConditions.Parse("ultra", null, Options));
            Assert.Throws<ArgumentException>(() => StillConditions.Parse(null, "deep", Options));
        }
    }
}
