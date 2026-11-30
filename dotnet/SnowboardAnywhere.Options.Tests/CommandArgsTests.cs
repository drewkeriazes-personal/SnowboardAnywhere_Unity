using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;

namespace SnowboardAnywhere.Options.Tests
{
    public class CommandArgsTests
    {
        static CommandArgs Args(params string[] words) => new CommandArgs(words);

        [Test]
        public void GetReadsTheWordAfterTheName()
        {
            var a = Args("Unity.exe", "-out", "docs/x", "-notrees", "-x", "-620");
            Assert.That(a.Get("-out"), Is.EqualTo("docs/x"));
            Assert.That(a.Get("-x"), Is.EqualTo("-620"), "a negative number is a value, not a name");
            Assert.That(a.Get("-missing"), Is.Null);
        }

        [Test]
        public void GetIsNullWhenTheNameIsLast()
        {
            Assert.That(Args("Unity.exe", "-out").Get("-out"), Is.Null);
        }

        [Test]
        public void HasFindsFlags()
        {
            var a = Args("Unity.exe", "-notrees");
            Assert.That(a.Has("-notrees"), Is.True);
            Assert.That(a.Has("-nowells"), Is.False);
            Assert.That(a.Has("-NOTREES"), Is.False, "names are case sensitive, as before");
        }

        [Test]
        public void NumberIsInvariantWhateverTheCulture()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE"); // a comma decimal separator
                var a = Args("-h", "99.7", "-y", "1e3");
                Assert.That(a.Number("-h", 0), Is.EqualTo(99.7));
                Assert.That(a.Number("-y"), Is.EqualTo(1000));
                Assert.That(Args("-size", "1280x720").Size(1, 1), Is.EqualTo((1280, 720)));
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }

        [Test]
        public void NumberFallsBackOnlyWhenAbsent()
        {
            Assert.That(Args().Number("-fov", 75), Is.EqualTo(75));
            Assert.Throws<ArgumentException>(() => Args("-fov", "wide").Number("-fov", 75));
            var e = Assert.Throws<ArgumentException>(() => Args().Number("-x"));
            Assert.That(e.Message, Does.Contain("-x is required"));
        }

        [Test]
        public void SizeReadsWidthByHeight()
        {
            Assert.That(Args().Size(960, 540), Is.EqualTo((960, 540)));
            Assert.That(Args("-size", "1920x1080").Size(960, 540), Is.EqualTo((1920, 1080)));
        }

        [TestCase("1280")]
        [TestCase("1280x")]
        [TestCase("1280x720x2")]
        [TestCase("0x720")]
        [TestCase("wide")]
        public void SizeRejectsAnythingButWxH(string size)
        {
            Assert.Throws<ArgumentException>(() => Args("-size", size).Size(1, 1));
        }
    }
}
