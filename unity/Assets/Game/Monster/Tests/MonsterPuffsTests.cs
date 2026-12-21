using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.Monster.EatTimeline;

namespace SnowboardAnywhere.Game.Monster.Tests
{
    /// <summary>
    /// The Outrun monsters' snow into the puffs (TS Monsters.update, Eat.update): the gallop spray at a footfall off a lift,
    /// the tree puffs, and the eat sequence's bursts and spat board, on flat ground. Edit mode.
    /// </summary>
    public sealed class MonsterPuffsTests
    {
        /// <summary>flat snow at `z`, or no ground at all (NaN)</summary>
        internal sealed class Flat : IGround
        {
            readonly double z;
            public Flat(double z) => this.z = z;
            public double groundHeight(double x, double y, double zz = double.NaN) => z;
            public double[] groundNormal(double x, double y, double[] o = null, double zz = double.NaN)
            {
                o ??= new double[3];
                o[0] = 0; o[1] = 0; o[2] = 1;
                return o;
            }
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        static readonly IGround Snow = new Flat(100);
        Monsters monsters;

        [TearDown]
        public void Gone() => monsters?.Destroy();

        static List<MonsterState> One(MonsterMode mode = MonsterMode.trail, bool footfall = true, double speed = 8) =>
            new List<MonsterState> { new MonsterState { id = 0, x = 0, y = 0, z = 100, speed = speed, mode = mode, footfall = footfall } };

        [Test]
        public void AFootfallThrowsSnowOffTheFootButNotOnALift()
        {
            var ring = new PuffRing(1);
            monsters = new Monsters(ring);
            monsters.Update(One(footfall: false), Snow, 1 / 60f);
            Assert.AreEqual(0, ring.Emitted, "no footfall, no spray");
            monsters.Update(One(), Snow, 1 / 60f);
            Assert.AreEqual(18, ring.Emitted, "a footfall at 8 m/s: 10 + 8");
            var foot = ring.Ring[0].P0;
            Assert.That(foot.Y, Is.InRange(100 - 0.3f, 100 + 0.6f), "off the foot on the snow");
            monsters.Update(One(MonsterMode.lift), Snow, 1 / 60f);
            Assert.AreEqual(18, ring.Emitted, "a lift hop throws none");
            monsters.Update(One(), Snow, 1 / 60f, posing: 0);
            Assert.AreEqual(18, ring.Emitted, "the monster the eat holds throws none");
        }

        [Test]
        public void SnappedTrunksPuffFromTheGroundOrTheMonster()
        {
            var ring = new PuffRing(1);
            monsters = new Monsters(ring);
            var snapped = new List<(double, double, double)> { (5, 6, 130) };
            monsters.PuffTrees(snapped, Snow);
            Assert.AreEqual(25, ring.Emitted, "TS's 25 off a trunk");
            Assert.That(WorldFrame.ToPack(ring.Ring[0].P0).z, Is.InRange(101.4, 105.6), "2 to 5 m up from the snow");
            monsters.PuffTrees(snapped, new Flat(double.NaN));
            Assert.That(WorldFrame.ToPack(ring.Ring[25].P0).z, Is.InRange(131.4, 135.6), "no ground: from the monster");
            monsters.PuffAway(One());
            Assert.AreEqual(110, ring.Emitted, "the exit cloud: 60 a monster");
        }

        [Test]
        public void NoPuffsNoSnow()
        {
            monsters = new Monsters();
            Assert.DoesNotThrow(() =>
            {
                monsters.Update(One(), Snow, 1 / 60f);
                monsters.PuffTrees(new List<(double, double, double)> { (5, 6, 130) }, Snow);
                monsters.PuffAway(One());
            });
        }

        MonsterEat Caught(PuffRing ring, out MonsterView v)
        {
            monsters = new Monsters(ring);
            var m = One(footfall: false, speed: 0);
            monsters.Update(m, Snow, 1 / 60f);
            v = monsters.View(0);
            var eat = new MonsterEat(ring, monsters.group);
            eat.Start(m[0], 0, 1.5, 100);
            return eat;
        }

        [Test]
        public void TheEatThrowsItsPuffsAndSticksTheBoardInTheSnow()
        {
            var ring = new PuffRing(1);
            var eat = Caught(ring, out var v);
            var heard = new List<Cue>();
            bool shownAfterBite = false;
            for (int i = 0; i < 60 * 8 && !eat.done; i++)
            {
                eat.Update(v, Snow, 1 / 60f);
                heard.AddRange(eat.Cues);
                eat.Cues.Clear();
                if (heard.Count >= 3 && eat.riderShown) shownAfterBite = true; // roar, pop, gulp
            }
            Assert.True(eat.done, "the card can show");
            Assert.AreEqual(new List<Cue> { Cue.Roar, Cue.Pop, Cue.Gulp, Cue.Gulp, Cue.Spit, Cue.Burp, Cue.Sting }, heard);
            Assert.False(shownAfterBite, "the rider is gone from the first gulp");
            Assert.AreEqual(60 + 80 + 70 + 20, ring.Emitted, "the rip's snow and confetti, the burp, the board landing");
            Assert.True(eat.BoardStuck, "the board stuck in the snow");
            Assert.AreEqual(100.55f, eat.Board.position.y, 1e-3f, "0.55 m up out of it");
            Assert.That(Vector3.Angle(eat.Board.forward, Vector3.down), Is.LessThan(20), "nose down");
            eat.End();
            Assert.False(eat.Board.gameObject.activeSelf, "gone with the sequence");
        }

        [Test]
        public void OverNoGroundTheBoardFallsOn()
        {
            var ring = new PuffRing(1);
            var eat = Caught(ring, out var v);
            var none = new Flat(double.NaN);
            for (int i = 0; i < 60 * 8 && !eat.done; i++) eat.Update(v, none, 1 / 60f);
            Assert.True(eat.Board.gameObject.activeSelf, "spat");
            Assert.False(eat.BoardStuck, "never lands where nothing is loaded");
            Assert.Less(eat.Board.position.y, 100, "falling on past where the snow would be");
            eat.Start(new MonsterState { id = 0, z = 100 }, 0, 1.5, 100);
            Assert.False(eat.Board.gameObject.activeSelf, "a new catch hides it");
        }
    }
}
