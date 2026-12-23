using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using MB = SnowboardAnywhere.Game.Monster.MonsterView.MB;

namespace SnowboardAnywhere.Game.Monster.Tests
{
    /// <summary>
    /// The modelled yeti (Resources/Yeti.asset) on the game's bones: his size and reach, his two heads, his distances and
    /// his hair. Edit mode, on the shipped model, through the calls the game makes.
    /// </summary>
    public sealed class YetiTests
    {
        const float Dt = 1 / 60f;
        static readonly IGround Snow = new MonsterPuffsTests.Flat(100);
        readonly List<MonsterState> run = new List<MonsterState>();
        Monsters monsters;
        Camera cam;

        [SetUp]
        public void Make()
        {
            cam = new GameObject("eye").AddComponent<Camera>();
            monsters = new Monsters();
            run.Clear();
        }

        [TearDown]
        public void Gone()
        {
            monsters.Destroy();
            Object.DestroyImmediate(cam.gameObject);
        }

        MonsterState Add(int id, double x = 0)
        {
            var m = new MonsterState { id = id, x = x, z = 100, speed = 9, mode = MonsterMode.trail };
            run.Add(m);
            return m;
        }

        /// <summary>a frame of the run, each monster on by his stride and his way north</summary>
        void Frame(float dt = Dt)
        {
            foreach (var m in run)
            {
                m.y += m.speed * dt;
                m.phase = (m.phase + 1.5 * dt) % 1;
            }
            monsters.Update(run, Snow, dt);
        }

        MonsterView View(int id)
        {
            var v = monsters.View(id);
            v.Viewer = cam;
            return v;
        }

        static string[] Drawn(MonsterView v) =>
            v.root.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).Select(r => r.name).ToArray();

        static void OneHead(MonsterView v, string when)
        {
            var on = Drawn(v);
            string body = "Yeti_LOD" + v.Distance;
            Assert.AreEqual(2, on.Length, $"{when}: {string.Join(", ", on)}");
            Assert.Contains(body, on, when);
            Assert.True(on.Contains(body + "_Closed") ^ on.Contains(body + "_Open"), $"{when}: one head");
        }

        static Transform Bone(MonsterView v, string name) => v.root.GetComponentsInChildren<Transform>().First(t => t.name == name);

        [Test]
        public void HisBonesAreTheGamesSoHisReachAndStrideAre()
        {
            Add(0);
            Frame();
            var v = View(0);
            foreach (var (bone, at) in new[]
            {
                (MB.Spine, new Vector3(0, 0.30f, 0)), (MB.Chest, new Vector3(0, 0.34f, 0)), (MB.Neck, new Vector3(0, 0.30f, 0)),
                (MB.Head, new Vector3(0, 0.18f, 0)), (MB.LArm, new Vector3(-0.46f, 0.20f, 0)), (MB.RArm, new Vector3(0.46f, 0.20f, 0)),
                (MB.LFore, new Vector3(0, -0.98f, 0)), (MB.RHand, new Vector3(0, -0.92f, 0)),
                (MB.LThigh, new Vector3(-0.26f, -0.10f, 0)),
                (MB.RShin, new Vector3(0, -0.92f, 0)), (MB.LFoot, new Vector3(0, -0.86f, 0)),
            })
                Assert.That(Vector3.Distance(v[bone].localPosition, at), Is.LessThan(2e-3f),
                    $"{bone} at {v[bone].localPosition:F4}, not {at:F4}");
        }

        [Test]
        public void TheSkinFollowsTheBonesTheRightWayRound()
        {
            Add(0);
            Frame();
            var v = View(0);
            var skin = v.root.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name == "Yeti_LOD0");
            var baked = new Mesh();
            skin.BakeMesh(baked, true);
            var at = baked.vertices.Select(p => skin.transform.TransformPoint(p)).ToArray();
            Object.DestroyImmediate(baked);
            float top = at.Max(p => p.y), low = at.Min(p => p.y);
            Assert.That(low, Is.InRange(99.4f, 100.6f), "his feet are on the snow");
            Assert.That(top, Is.InRange(103.5f, 106.5f), "and his hands overhead");
            foreach (var hand in new[] { MB.LHand, MB.RHand, MB.LFoot, MB.RFoot })
                Assert.That(at.Min(p => Vector3.Distance(p, v[hand].position)), Is.LessThan(0.25f), $"{hand} has a hand or foot on it");
            // he runs north (+z) and his left is west
            Assert.Less(v[MB.LArm].position.x, v[MB.RArm].position.x);
            Assert.Greater(Bone(v, "LEye").position.z, v[MB.Head].position.z, "his face is on his front");
        }

        [Test]
        public void TheOpenHeadTakesTheShutOnesPlaceAndNeverBothOrNeither()
        {
            Add(0);
            Frame();
            var v = View(0);
            float widest = 0;
            for (int i = 0; i < 600; i++)
            {
                float open = 0.5f - 0.5f * Mathf.Cos(i * 0.05f), away = 5 + i * 0.15f;
                cam.transform.position = v[MB.Chest].position + Vector3.back * away;
                if (i % 150 < 100) v.Eat(0, 0, 100, 0, 0, null, null, 0, open, Snow, Dt);
                else v.Lodge(LodgePose.Seated, new Vector3(0, 100, 0), Quaternion.identity, Dt);
                OneHead(v, $"frame {i}");
                float turn = Quaternion.Angle(Quaternion.identity, v[MB.Jaw].localRotation) * Mathf.Deg2Rad;
                bool shut = Drawn(v).Any(n => n.EndsWith("_Closed"));
                if (shut) Assert.Less(turn, 0.1f, $"frame {i}: the shut head's jaw stays shut");
                else Assert.That(turn, Is.InRange(0.33f, 0.66f), $"frame {i}: the open one's as far as it was modelled for");
                widest = Mathf.Max(widest, turn);
            }
            Assert.Greater(widest, 0.6f);
        }

        [Test]
        public void HeRoarsInTheChaseAndRestsInTheLodge()
        {
            Add(0);
            Frame();
            var v = View(0);
            for (int i = 0; i < 120; i++)
            {
                Frame();
                Assert.True(Drawn(v).Any(n => n.EndsWith("_Open")), $"frame {i}");
            }
            v.Lodge(LodgePose.Leaning, new Vector3(0, 100, 0), Quaternion.identity, Dt);
            Assert.True(Drawn(v).Any(n => n.EndsWith("_Closed")));
        }

        [Test]
        public void ADistanceIsHeldThroughItsGap()
        {
            foreach (float edge in new[] { 14f, 45f })
            {
                int near = YetiDistance(edge - 1, 0), far = YetiDistance(edge + 1, near);
                Assert.AreEqual(near + 1, far);
                Assert.AreEqual(far, YetiDistance(edge - 0.5f, far), "back a step: still the far one");
                Assert.AreEqual(near, YetiDistance(edge * 0.8f, far), "well inside: the near one");
            }
        }

        /// <summary>the distance drawn for a view that drew `from` last, `metres` from the camera</summary>
        int YetiDistance(float metres, int from)
        {
            if (run.Count == 0) Add(0);
            Frame();
            var v = View(0);
            foreach (float at in new[] { new[] { 5f, 30f, 100f }[from], metres })
            {
                cam.transform.position = v[MB.Chest].position + Vector3.right * at;
                v.Lodge(LodgePose.Seated, v.root.position, v.root.rotation, 0);
                cam.transform.position = v[MB.Chest].position + Vector3.right * at;
                v.Lodge(LodgePose.Seated, v.root.position, v.root.rotation, 0);
            }
            return v.Distance;
        }

        [Test]
        public void HisHairTrailsHimAndStaysBoundedAtAnyFrameRate()
        {
            Add(0);
            for (int i = 0; i < 60; i++) Frame();
            var v = View(0);
            Assert.Less(v.HairLag(0).z, -0.05f, "running north, it streams south");
            foreach (float dt in new[] { 0, 0.5f, 0, 1e-4f, 0.1f, 0.5f, 3f, Dt })
            {
                Frame(dt);
                for (int part = 0; part < 6; part++)
                {
                    float lag = v.HairLag(part).magnitude;
                    Assert.True(lag <= 0.76f, $"part {part} after {dt} s: {lag}"); // false for a NaN too
                }
            }
        }

        [Test]
        public void HisHairHangsStillWhenHeWasMovedOrHidden()
        {
            var m = Add(0);
            for (int i = 0; i < 60; i++) Frame();
            m.y += 500;
            Frame();
            Assert.That(View(0).HairLag(0).magnitude, Is.LessThan(0.05f), "placed 500 m on");
            for (int i = 0; i < 60; i++) Frame();
            Assert.Greater(View(0).HairLag(0).magnitude, 0.05f);
            monsters.Update(new List<MonsterState>(), Snow, Dt);
            m.y += 2;
            Frame();
            Assert.That(View(0).HairLag(0).magnitude, Is.LessThan(0.05f), "not drawn for a frame");
        }

        [Test]
        public void TwoYetisKeepTheirOwnHairAndDistance()
        {
            Add(0);
            Add(1, 80).speed = 0;
            for (int i = 0; i < 60; i++)
            {
                Frame();
                View(0);
                View(1);
                cam.transform.position = View(0).root.position;
            }
            Assert.AreEqual(0, View(0).Distance);
            Assert.AreEqual(2, View(1).Distance);
            Assert.Greater(View(0).HairLag(0).magnitude, 3 * View(1).HairLag(0).magnitude);
        }

        [Test]
        public void OneSetGoneLeavesTheOtherDrawing()
        {
            Add(0);
            var other = new Monsters();
            other.Update(run, Snow, Dt);
            other.Destroy();
            Frame();
            var v = View(0);
            foreach (var r in v.root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Assert.True(r.sharedMesh != null, r.name);
                Assert.True(r.sharedMaterials.All(m => m != null && m.shader.isSupported), r.name);
            }
        }

        [Test]
        public void TheMugStandsLevelInHisHandAndComesToHisMouth()
        {
            Add(0);
            Frame();
            var v = View(0);
            foreach (var pose in new[] { LodgePose.Seated, LodgePose.Leaning })
            {
                v.Lodge(pose, new Vector3(0, 100, 0), Quaternion.Euler(0, 40, 0), Dt);
                Assert.Greater(v.MugHand.up.y, 0.9f, $"{pose}: level");
                float held = Vector3.Distance(v.MugHand.position, v.Mouth);
                var beside = v.root.InverseTransformVector(v.MugHand.position - v[MB.RHand].position);
                Assert.True(Mathf.Abs(beside.x) > 0.2f && beside.z > 0.2f, $"{pose}: beside his fist as you see it, not behind it ({beside})");
                v.Lodge(pose, new Vector3(0, 100, 0), Quaternion.Euler(0, 40, 0), Dt, 1);
                Assert.Less(Vector3.Distance(v.MugHand.position, v.Mouth), held, $"{pose}: a sip brings it nearer");
                float rim = v.MugHand.TransformPoint(0, 0.15f, 0).y;
                Assert.That(rim, Is.EqualTo(v.Mouth.y).Within(0.1f), $"{pose}: its rim at his lips, not his eyes");
                Assert.That(v[MB.LFoot].position.y, Is.EqualTo(100.12f).Within(0.02f), $"{pose}: a foot on the floor");
            }
        }
    }
}
