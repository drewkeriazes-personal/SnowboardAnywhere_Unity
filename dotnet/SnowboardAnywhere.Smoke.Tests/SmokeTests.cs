using NUnit.Framework;

namespace SnowboardAnywhere.Smoke.Tests
{
    // FEAT-401 (U-03): proves the dotnet test job builds and runs an NUnit 3 project.
    public class SmokeTests
    {
        [Test]
        public void RunsUnderNUnit()
        {
            Assert.That(1 + 1, Is.EqualTo(2));
        }
    }
}
