using System;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

[assembly: SnowboardAnywhere.Sim.Tests.MogulShapeReset]

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// <see cref="Moguls.Shape"/> is a static every mogul evaluation reads, so before every test in this assembly it goes
    /// back to <see cref="MogulShape.Default"/>, the shape the game rides: a test that sets another shape cannot leak it
    /// into whichever test runs next.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class MogulShapeResetAttribute : Attribute, ITestAction
    {
        public ActionTargets Targets => ActionTargets.Test | ActionTargets.Suite;

        public void BeforeTest(ITest test) => Moguls.Shape = MogulShape.Default;

        public void AfterTest(ITest test) { }
    }
}
