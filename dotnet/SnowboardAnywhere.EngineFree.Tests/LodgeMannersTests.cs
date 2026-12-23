using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Monster;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The yeti in the gear room: calm, one thing at a time, never a jerk.</summary>
    public class LodgeMannersTests
    {
        const float Dt = 1 / 60f;

        static List<(float sip, float glance, float nod)> Watch(LodgeManners m, float seconds, System.Action<int> each = null)
        {
            var seen = new List<(float, float, float)>();
            for (int i = 0; i < seconds / Dt; i++)
            {
                each?.Invoke(i);
                m.Frame(Dt);
                seen.Add((m.Sip, m.Glance, m.Nod));
            }
            return seen;
        }

        [Test]
        public void HeSipsNowAndThenAndMostlyDoesNot()
        {
            var seen = Watch(new LodgeManners(4), 300);
            int sips = Enumerable.Range(1, seen.Count - 1).Count(i => seen[i].sip == 1 && seen[i - 1].sip < 1);
            Assert.That(sips, Is.InRange(11, 18), "in five minutes");
            Assert.That(seen.Count(s => s.sip > 0) / (double)seen.Count, Is.LessThan(0.35));
            Assert.That(seen.All(s => s.glance == 0 && s.nod == 0), "nobody did anything");
        }

        [Test]
        public void NothingHeDoesJumps()
        {
            var m = new LodgeManners(4);
            var seen = Watch(m, 120, i => { if (i % 97 == 0) m.Notice(); if (i % 53 == 0) m.Pass(); });
            for (int i = 1; i < seen.Count; i++)
            {
                Assert.That(seen[i].sip, Is.EqualTo(seen[i - 1].sip).Within(0.02), $"sip {i}");
                Assert.That(seen[i].glance, Is.EqualTo(seen[i - 1].glance).Within(0.04), $"glance {i}");
                Assert.That(seen[i].nod, Is.EqualTo(seen[i - 1].nod).Within(0.07), $"nod {i}");
            }
        }

        [Test]
        public void HeLooksOverAtAChangeAndBack()
        {
            var m = new LodgeManners(4);
            m.Notice();
            var seen = Watch(m, 4.5f);
            Assert.That(seen[5].glance, Is.EqualTo(0), "not the instant it changes");
            Assert.That(seen.Max(s => s.glance), Is.EqualTo(1));
            Assert.That(seen.Last().glance, Is.EqualTo(0));
        }

        [Test]
        public void HeNeverTurnsOrNodsWithTheMugAtHisMouth()
        {
            var m = new LodgeManners(4);
            var seen = Watch(m, 300, i => { if (i % 400 == 0) m.Notice(); if (i % 150 == 0) m.Pass(); });
            Assert.That(seen.All(s => s.sip == 0 || (s.glance == 0 && s.nod == 0)));
            Assert.That(seen.Any(s => s.sip == 1) && seen.Any(s => s.glance == 1), "both still happen");
        }

        [Test]
        public void ChangingEverythingAtOnceKeepsHimLookingAndNeverStopsHisBeer()
        {
            var m = new LodgeManners(4);
            var seen = Watch(m, 8, i => { if (i < 240 && i % 20 == 0) m.Notice(); });
            Assert.That(seen.Skip(75).Take(180).All(s => s.glance == 1), "his eyes stay on you");
            Assert.That(seen.Take(240).All(s => s.sip == 0) && seen.Concat(Watch(m, 6)).Any(s => s.sip == 1),
                "and the sip he put off comes after");
        }

        [Test]
        public void AWalkRoundTheStopsGetsOneNod()
        {
            var m = new LodgeManners(4);
            var seen = Watch(m, 4, i => { if (i % 72 == 0) m.Pass(); });
            Assert.That(Enumerable.Range(1, seen.Count - 1).Count(i => seen[i].nod > 0 && seen[i - 1].nod == 0), Is.LessThanOrEqualTo(1));
            Assert.That(seen.Max(s => s.nod), Is.GreaterThan(0.99));
        }

        [Test]
        public void ALongFrameLeavesHimSane()
        {
            var m = new LodgeManners(4);
            m.Notice();
            for (int i = 0; i < 50; i++)
            {
                m.Frame(3);
                Assert.That(new[] { m.Sip, m.Glance, m.Nod }, Has.All.InRange(0f, 1f));
            }
        }
    }
}
