using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.Monster.EatTimeline;

namespace SnowboardAnywhere.Game.Monster.Tests
{
    /// <summary>
    /// The eat's rip in half (TS Eat.ts, `outrun.gentle` off): whole until the pop, then the top half in the right hand
    /// until the first gulp and the legs in the left until the second; gentle, whole until the first gulp. Edit mode, on a
    /// real rider view, with the monster at an angle so the halves' facing is not the identity.
    /// </summary>
    public sealed class MonsterEatSplitTests
    {
        const float Dt = 1 / 60f;
        static readonly IGround Snow = new MonsterPuffsTests.Flat(100);
        readonly List<Object> made = new List<Object>();
        Monsters monsters;

        [TearDown]
        public void Gone()
        {
            monsters?.Destroy();
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        MonsterEat Caught(bool gentle, out MonsterView v, out RiderView rider, out MonsterState m)
        {
            var root = new GameObject("rider root");
            made.Add(root);
            rider = new RiderView(root.transform);
            monsters = new Monsters(new PuffRing(1));
            var list = new List<MonsterState> { new MonsterState { id = 0, x = 0, y = 0, z = 100, mode = MonsterMode.trail } };
            m = list[0];
            monsters.Update(list, Snow, Dt);
            v = monsters.View(0);
            var eat = new MonsterEat(null, monsters.group);
            eat.Start(m, 1.2, 1.0, 100, rider, gentle); // the rider off to one side: a heading of about 50 deg
            return eat;
        }

        static Transform Bone(Transform half, RiderRig.B b) =>
            half.GetComponentsInChildren<Transform>(true).First(t => t.name == b.ToString());

        int Halves() => monsters.group.Cast<Transform>().Count(t => t.name == "rider top half" || t.name == "rider legs");

        [Test]
        public void TheRiderTearsAtTheRipAndEachHalfGoesAtItsBite()
        {
            var eat = Caught(false, out var v, out var rider, out var m);
            Assert.NotNull(eat.Top, "a top half");
            Assert.NotNull(eat.Legs, "and the legs");
            Assert.AreEqual(2, Halves());
            int gulps = 0, tornFrames = 0, topFrames = 0, legsFrames = 0;
            bool popped = false;
            for (int i = 0; i < 60 * 8 && !eat.done; i++)
            {
                eat.Update(v, Snow, Dt);
                foreach (var c in eat.Cues)
                {
                    if (c == Cue.Pop) popped = true;
                    if (c == Cue.Gulp) gulps++;
                }
                eat.Cues.Clear();
                bool top = eat.Top.gameObject.activeSelf, legs = eat.Legs.gameObject.activeSelf;
                if (!popped)
                {
                    Assert.True(eat.riderShown && !top && !legs, $"frame {i}: whole until the pop");
                    continue;
                }
                tornFrames++;
                Assert.False(eat.riderShown, $"frame {i}: the whole rider hidden once torn");
                Assert.AreEqual(gulps < 1, top, $"frame {i}: the top half until the first gulp");
                Assert.AreEqual(gulps < 2, legs, $"frame {i}: the legs until the second");
                if (top)
                {
                    topFrames++;
                    Assert.Less(Vector3.Distance(Bone(eat.Top, RiderRig.B.Spine1).position, v.rHand), 1e-3f,
                        $"frame {i}: held by the chest in the right hand");
                    Assert.Less(Quaternion.Angle(eat.Top.rotation, eat.RiderFacing), 0.01f, $"frame {i}: facing the monster");
                }
                if (legs)
                {
                    legsFrames++;
                    Assert.Less(Vector3.Distance(Bone(eat.Legs, RiderRig.B.Hips).position, v.lHand), 1e-3f,
                        $"frame {i}: held by the hips in the left hand");
                }
            }
            Assert.True(eat.done);
            Assert.That(tornFrames, Is.GreaterThan(0));
            Assert.That(topFrames, Is.GreaterThan(0));
            Assert.That(legsFrames, Is.GreaterThan(topFrames), "the legs outlast the top by a bite");
            Assert.Greater(Quaternion.Angle(eat.RiderFacing, Quaternion.identity), 10, "the test's facing is not the identity");
            Assert.True(rider.Group.gameObject.activeSelf, "the live rider's own object is left to its owner");
            eat.Start(m, 1.2, 1.0, 100, rider, false);
            Assert.AreEqual(2, Halves(), "a second catch replaces the halves, never stacks them");
            eat.End();
            Assert.AreEqual(0, Halves(), "gone with the sequence");
            Assert.Null(eat.Top);
        }

        [Test]
        public void GentleSwallowsTheRiderWhole()
        {
            var eat = Caught(true, out var v, out _, out _);
            Assert.Null(eat.Top, "no halves");
            Assert.AreEqual(0, Halves());
            int gulps = 0;
            for (int i = 0; i < 60 * 8 && !eat.done; i++)
            {
                eat.Update(v, Snow, Dt);
                gulps += eat.Cues.Count(c => c == Cue.Gulp);
                eat.Cues.Clear();
                Assert.AreEqual(gulps < 1, eat.riderShown, $"frame {i}: whole until the first gulp");
            }
        }
    }
}
