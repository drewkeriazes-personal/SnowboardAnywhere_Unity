using NUnit.Framework;

namespace SnowboardAnywhere.EngineFree.Tests
{
    // The project's value is that the engine-free Assets files compile; this keeps dotnet test running it.
    public class EngineFreeTests
    {
        [Test]
        public void Compiles()
        {
            Assert.Pass();
        }
    }
}
