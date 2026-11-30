using System;
using System.Reflection;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Saves write numbers the way JS JSON.stringify does (Number::toString); expected strings printed by Node.</summary>
    public class JsonOutTests
    {
        static readonly Func<double, string> num = (Func<double, string>)Delegate.CreateDelegate(typeof(Func<double, string>),
            typeof(Rider).Assembly.GetType("SnowboardAnywhere.Sim.JsonOut", true).GetMethod("num", BindingFlags.Public | BindingFlags.Static));

        [TestCase(1e-5, "0.00001")]
        [TestCase(1e-6, "0.000001")]
        [TestCase(1e-7, "1e-7")]
        [TestCase(0.000001234, "0.000001234")]
        [TestCase(0.1, "0.1")]
        [TestCase(1.5, "1.5")]
        [TestCase(-2.25, "-2.25")]
        [TestCase(123456789.0, "123456789")]
        [TestCase(1e20, "100000000000000000000")]
        [TestCase(1e21, "1e+21")]
        [TestCase(1.5e21, "1.5e+21")]
        [TestCase(-1e-7, "-1e-7")]
        [TestCase(5e-324, "5e-324")]
        [TestCase(1.7976931348623157e308, "1.7976931348623157e+308")]
        [TestCase(0.30000000000000004, "0.30000000000000004")]
        [TestCase(100.0, "100")]
        [TestCase(1234.5678, "1234.5678")]
        [TestCase(-0.000015, "-0.000015")]
        [TestCase(2.5e-6, "0.0000025")]
        [TestCase(123e18, "123000000000000000000")]
        [TestCase(0.0, "0")]
        [TestCase(double.NaN, "null")]
        public void NumbersAsJsWritesThem(double v, string js) => Assert.That(num(v), Is.EqualTo(js));
    }
}
