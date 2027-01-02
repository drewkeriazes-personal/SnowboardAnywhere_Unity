using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Local;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The local in the gear room: a new place each visit, one thing at a time, and mugs that meet.</summary>
    public class LocalMannersTests
    {
        const float Dt = 1 / 60f;

        [Test]
        public void HalfTheVisitsFindHimAtTheGameAndTheRestChange([Values(1, 2, 3)] int seed)
        {
            var scenes = new LocalScenes(seed);
            var seen = Enumerable.Range(0, 400).Select(_ => scenes.Next()).ToList();
            static int Clothes(LocalScene s) => Math.Min((int)s, (int)LocalScene.Wax);
            Assert.That(seen.Count(s => s == LocalScene.Game), Is.InRange(160, 240), "about half of 400");
            var rest = seen.Where(s => s != LocalScene.Game).ToList();
            for (int i = 1; i < rest.Count; i++) Assert.That(Clothes(rest[i]), Is.Not.EqualTo(Clothes(rest[i - 1])), $"visit {i}");
            foreach (LocalScene s in Enum.GetValues(typeof(LocalScene)))
                Assert.That(seen.Count(x => x == s), Is.GreaterThan(15), $"{s} comes round");
        }

        [Test]
        public void TheToastMeetsOnceThenTheyDrink()
        {
            var toast = new Toast(3);
            var seen = new List<(float raise, float sip, bool clinked)>();
            for (int i = 0; i < 200 / Dt; i++)
            {
                toast.Frame(Dt, true);
                seen.Add((toast.Raise, toast.Sip, toast.Clinked));
            }
            var clinks = Enumerable.Range(0, seen.Count).Where(i => seen[i].clinked).ToList();
            Assert.That(clinks.Count, Is.InRange(3, 4), "in 200 s");
            foreach (int i in clinks)
            {
                Assert.That(seen[i].raise, Is.GreaterThan(0.97f), "both arms are at the meeting point");
                Assert.That(seen[i].sip, Is.Zero, "and neither drinks yet");
                Assert.That(seen.Skip(i).Take((int)(3 / Dt)).Max(s => s.sip), Is.EqualTo(1).Within(1e-3));
            }
            for (int i = 1; i < seen.Count; i++)
            {
                Assert.That(seen[i].raise, Is.EqualTo(seen[i - 1].raise).Within(0.05), $"raise {i}");
                Assert.That(seen[i].sip, Is.EqualTo(seen[i - 1].sip).Within(0.05), $"sip {i}");
            }
        }

        [Test]
        public void HeSmilesAtTheToastAndItOutlastsIt()
        {
            var him = new LocalManners(LocalScene.Cheers, 2);
            void Run(float seconds) { for (int i = 0; i < seconds / Dt; i++) him.Frame(Dt); }
            Run(1);
            Assert.That(him.Smile, Is.Zero, "the model's own slight one is all he has by himself");
            him.Pleased = 1;
            Run(0.8f);
            Assert.That(him.Smile, Is.GreaterThan(0.95f));
            him.Pleased = 0;
            Run(0.8f);
            Assert.That(him.Smile, Is.InRange(0.3f, 0.7f), "it goes slower than it came");
            Run(6);
            Assert.That(him.Smile, Is.LessThan(0.01f));
        }

        [Test]
        public void HisBrowsAreOnHisWorkUntilHeLooksOver()
        {
            var him = new LocalManners(LocalScene.Wax, 2);
            for (int i = 0; i < 2 / Dt; i++) him.Frame(Dt);
            Assert.That(him.Brows, Is.EqualTo(-0.5f).Within(0.01f));
            him.Notice();
            for (int i = 0; i < 1.6f / Dt; i++) him.Frame(Dt);
            Assert.That((him.Brows > 0.8f, him.Smile > 0.7f), Is.EqualTo((true, true)), "and smiles at what you picked");
        }

        [Test]
        public void TheToastWaitsForBothOfThem()
        {
            var toast = new Toast(3);
            for (int i = 0; i < 30 / Dt; i++)
            {
                toast.Frame(Dt, false);
                Assert.That((toast.Raise, toast.Sip, toast.Look), Is.EqualTo((0f, 0f, 0f)), "one of them is in the middle of something");
            }
            Assert.That(toast.On, "so neither starts anything else");
            toast.Frame(Dt, true);
            Assert.That(toast.Look, Is.GreaterThan(0));
        }

        [Test]
        public void HeldForAToastHeStartsNoSipOfHisOwn()
        {
            var m = new LocalManners(LocalScene.Cheers, 5) { Held = true };
            for (int i = 0; i < 60 / Dt; i++)
            {
                m.Notice();
                m.Frame(Dt);
                Assert.That((m.Sip, m.Glance), Is.EqualTo((0f, 0f)));
            }
            Assert.That(m.Free);
            m.Held = false;
            float most = 0;
            for (int i = 0; i < 2 / Dt; i++) { m.Frame(Dt); most = Math.Max(most, m.Glance); }
            Assert.That(most, Is.EqualTo(1), "and looks at the change once it is done");
        }

        [Test]
        public void AToastWaitsOutALookHeHadBegun()
        {
            var m = new LocalManners(LocalScene.Cheers, 5);
            m.Notice();
            for (int i = 0; i < 1 / Dt; i++) m.Frame(Dt);
            Assert.That(m.Free, Is.False);
            m.Held = true;
            for (int i = 0; i < 4 / Dt; i++) m.Frame(Dt);
            Assert.That(m.Free, "so the two do not wait for each other");
        }

        [Test]
        public void HeLooksOverAtAChangeAndBackInEveryScene([Values] LocalScene scene)
        {
            var m = new LocalManners(scene, 5);
            m.Notice();
            var seen = new List<float>();
            for (int i = 0; i < 5 / Dt; i++) { m.Frame(Dt); seen.Add(m.Glance); }
            Assert.That(seen[5], Is.Zero, "not the instant it changes");
            Assert.That(seen.Max(), Is.EqualTo(1));
            Assert.That(seen.Last(), Is.Zero);
        }

        [Test]
        public void AtTheDeskHeTypesPointsAndLeansBackAndHisHandsDoOneThing()
        {
            var m = new LocalManners(LocalScene.Desk, 5);
            bool typed = false, pointed = false, leant = false;
            for (int i = 0; i < 120 / Dt; i++)
            {
                m.Frame(Dt);
                typed |= m.Typing > 0.95f;
                pointed |= m.Mousing > 0.95f;
                leant |= m.Leaning > 0.95f;
                Assert.That(m.Typing + m.Mousing, Is.LessThan(1.01f));
            }
            Assert.That((typed, pointed, leant), Is.EqualTo((true, true, true)));
        }

        [Test]
        public void HisToolIsOffTheBoardWhenHeLooksAway([Values(LocalScene.Wax, LocalScene.Bolts)] LocalScene scene)
        {
            var m = new LocalManners(scene, 5);
            for (int i = 0; i < 8 / Dt; i++) m.Frame(Dt);
            m.Notice();
            for (int i = 0; i < 5 / Dt; i++)
            {
                float was = m.Stroke;
                m.Frame(Dt);
                Assert.That(m.Stroke, Is.EqualTo(was).Within(0.1), "no jump in the stroke");
                if (m.Glance == 1) Assert.That(m.Lifted, Is.GreaterThan(0.9f));
            }
        }
    }
}
