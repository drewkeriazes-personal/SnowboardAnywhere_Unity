using System.Globalization;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>On a PC set to a decimal comma, the game still writes and reads TS's point.</summary>
    public class GameCultureTests
    {
        [Test]
        public void NumbersUseAPointOnACommaPc()
        {
            var was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.That($"{1.5:F1}x", Is.EqualTo("1,5x"), "the PC's own culture, before the game sets its own");
                GameCulture.Apply();
                Assert.That($"{1.5:F1}x", Is.EqualTo("1.5x"));
                Assert.That(double.Parse("1.5"), Is.EqualTo(1.5));
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
            }
        }
    }
}
