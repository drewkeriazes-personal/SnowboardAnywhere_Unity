using System;
using System.Reflection;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What a kept step makes of the input: the ends and nothing exact, a slack trigger not lost, no field left out.</summary>
    public class StepInputTests
    {
        static Input Back(Input i)
        {
            // dirty, so a field To leaves alone shows
            var o = new Input { Steer = 0.3, TuckDepth = 0.3, Tuck = true, Grab = true, JumpReleased = true, PressButton = 1 };
            new StepInput(i, false).To(o);
            return o;
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(-1, -1)]
        [TestCase(1.5, 1)]
        [TestCase(double.NaN, 0)]
        [TestCase(double.NegativeInfinity, -1)]
        public void NothingAndAllTheWayAreExact(double steer, double kept) =>
            Assert.That(Back(new Input { Steer = steer }).Steer, Is.EqualTo(kept));

        [Test]
        public void ASlackTriggerIsStillPulled() =>
            Assert.That(Back(new Input { AcrossLeft = 1e-3 }).AcrossLeft, Is.GreaterThan(0).And.EqualTo(1e-3).Within(2e-5));

        [Test]
        public void EveryFieldOfTheInputIsKept()
        {
            foreach (var f in typeof(Input).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                foreach (int way in new[] { 1, -1 })
                {
                    var i = new Input();
                    object v = f.FieldType == typeof(bool) ? way > 0 : (object)Convert.ChangeType(way, f.FieldType);
                    f.SetValue(i, v);
                    var o = Back(i);
                    foreach (var g in typeof(Input).GetFields(BindingFlags.Instance | BindingFlags.Public))
                        Assert.That(g.GetValue(o), Is.EqualTo(g.GetValue(i)), $"{f.Name} {v}: {g.Name}");
                }
            }
        }

        [Test]
        public void TheBoostIsKeptBesideThem()
        {
            Assert.That(new StepInput(new Input(), true).Boost);
            Assert.That(new StepInput(new Input(), false).Boost, Is.False);
            Assert.That(new StepInput(new Input(), true), Is.Not.EqualTo(new StepInput(new Input(), false)));
        }
    }
}
