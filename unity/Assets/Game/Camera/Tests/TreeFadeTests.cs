using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Tests
{
    /// <summary>FEAT-449 (U-60): the see-through run (TS TreeFade.update) on flat ground, against treefadecheck's ease and TS's constants</summary>
    public sealed class TreeFadeTests
    {
        const float DT = 1 / 60f;
        GameObject go;
        Camera cam;

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("camera", typeof(Camera));
            cam = go.GetComponent<Camera>();
            WorldFrame.SetOrigin(0, 0, 0);
        }

        [TearDown]
        public void TearDown()
        {
            TreeFade.Off();
            Object.DestroyImmediate(go);
        }

        static double Flat(double x, double y) => 100;

        [Test]
        public void EasesInAndOutOverAThirdOfASecond()
        {
            var f = new TreeFade();
            for (int i = 0; i < 60; i++) f.Update(cam, 0, 0, 100, 0, 8, Flat, DT, true);
            Assert.AreEqual(1, f.k);
            for (int i = 0; i < 4; i++) f.Update(cam, 0, 0, 100, 0, 8, Flat, DT, false);
            Assert.That(f.k, Is.InRange(0.4f, 0.99f), "after 4 frames off it is still easing out");
            for (int i = 0; i < 60; i++) f.Update(cam, 0, 0, 100, 0, 8, Flat, DT, false);
            Assert.AreEqual(0, f.k);
            Assert.AreEqual(0, Shader.GetGlobalFloat("_TreeFadeK"));
        }

        [Test]
        public void TheRunLooksAheadAlongTheTravelAndTheBoardsPath()
        {
            var f = new TreeFade();
            f.Update(cam, 0, 0, 100, 0, 8, Flat, DT, true); // the lane snaps on its first frame
            Assert.That(Vector3.Distance(f.rider, new Vector3(0, 101, 0)), Is.LessThan(1e-5f), "the rider 1 m over the board");
            Assert.That(Vector3.Distance(f.next, new Vector3(0, 101, 4)), Is.LessThan(1e-5f), "the board's path half a second on");
            Assert.That(Vector3.Distance(f.ahead, new Vector3(0, 101, 18)), Is.LessThan(1e-4f), "10 m plus 1 m per m/s, 1 m over the snow");
            Assert.AreEqual(f.ahead, f.aheadSlow);
            // turned 90 degrees east: the slow point trails the quick one, both swing from north toward east
            for (int i = 0; i < 15; i++) f.Update(cam, 0, 0, 100, 8, 0, Flat, DT, true);
            Assert.That(f.ahead.x, Is.GreaterThan(f.aheadSlow.x));
            Assert.That(f.aheadSlow.z, Is.GreaterThan(f.ahead.z));
        }
    }
}
