using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>FEAT-429 (U-40): the frame flip and the eye camera pose, against vail/back-bowls-campbells's spot.json</summary>
    public sealed class EyeCameraTests
    {
        const double TolM = 1e-3, TolDeg = 1e-3;

        [TearDown]
        public void ResetOrigin() => WorldFrame.SetOrigin(0, 0, 0);

        [Test]
        public void PackAxesMapToUnity()
        {
            Assert.AreEqual(new Vector3(1, 0, 0), WorldFrame.ToUnity(1, 0, 0), "east");
            Assert.AreEqual(new Vector3(0, 0, 1), WorldFrame.ToUnity(0, 1, 0), "north");
            Assert.AreEqual(new Vector3(0, 1, 0), WorldFrame.ToUnity(0, 0, 1), "up");
            Assert.AreEqual(Vector3.forward, WorldFrame.View(0, 0) * Vector3.forward, "heading 0 looks north");
            Assert.That(Vector3.Distance(Vector3.right, WorldFrame.View(90, 0) * Vector3.forward), Is.LessThan(1e-6f), "heading 90 looks east");
            Assert.That((WorldFrame.View(0, 30) * Vector3.forward).y, Is.EqualTo(0.5f).Within(1e-6f), "pitch up looks up");
        }

        [Test]
        public void OriginRoundTrips()
        {
            WorldFrame.SetOrigin(-600, 100, 3000);
            var u = WorldFrame.ToUnity(-620, 93.9, 3378.25);
            Assert.That(u.x, Is.EqualTo(-20).Within(1e-5f));
            Assert.That(u.y, Is.EqualTo(378.25).Within(1e-4f));
            Assert.That(u.z, Is.EqualTo(-6.1f).Within(1e-5f));
            var (x, y, z) = WorldFrame.ToPack(u);
            Assert.That(x, Is.EqualTo(-620).Within(TolM));
            Assert.That(y, Is.EqualTo(93.9).Within(TolM));
            Assert.That(z, Is.EqualTo(3378.25).Within(TolM));
        }

        [Test]
        public void BackBowlsViewsPlaceTheCameraAtTheSpot()
        {
            string spot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "docs", "compare", "vail", "back-bowls-campbells", "spot.json"));
            var cam = new GameObject("eye").AddComponent<Camera>();
            try
            {
                var views = EyePose.FromSpot(spot);
                Assert.AreEqual(2, views.Count);
                foreach (var want in views)
                {
                    const double ground = 3384.5; // a height in Vail's range; the capture uses the pack's
                    Assert.AreEqual(ground, EyeCamera.Place(cam, want, (x, y) => ground));
                    var (got, roll) = EyeCamera.Measure(cam, ground);
                    Assert.That(got.x, Is.EqualTo(-620.0).Within(TolM), want.id);
                    Assert.That(got.y, Is.EqualTo(93.9).Within(TolM), want.id);
                    Assert.That(got.eye, Is.EqualTo(1.7).Within(TolM), want.id);
                    Assert.That(got.h, Is.EqualTo(want.id == "east" ? 99.7 : 305.9).Within(TolDeg), want.id);
                    Assert.That(got.pitch, Is.EqualTo(want.id == "east" ? -9.6 : 15.3).Within(TolDeg), want.id);
                    Assert.That(roll, Is.EqualTo(0).Within(TolDeg), want.id);
                    Assert.AreEqual(75f, cam.fieldOfView, want.id);
                    Assert.AreEqual(0.5f, cam.nearClipPlane);
                    Assert.AreEqual(300000f, cam.farClipPlane);
                }
            }
            finally { Object.DestroyImmediate(cam.gameObject); }
        }
    }
}
