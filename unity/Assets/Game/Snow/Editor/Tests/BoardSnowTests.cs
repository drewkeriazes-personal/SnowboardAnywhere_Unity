using NUnit.Framework;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Snow.EditorTests
{
    /// <summary>what the spray gets from the sim and the camera</summary>
    public sealed class BoardSnowTests
    {
        [Test]
        public void ALandingReachesTheSpray()
        {
            var r = new Rider(null, null) { OnGround = true, LandingShock = 0.7 };
            var b = BoardSnow.FromRider(r, Vector3.zero);
            Assert.IsTrue(b.OnGround);
            Assert.AreEqual(0.7, b.LandingShock);
        }

        [Test]
        public void ACameraCutSmearsNothing()
        {
            Assert.AreEqual(new Vector3(0, 0, 30), CameraMotion.Between(Vector3.zero, new Vector3(0, 0, 0.5f), 1 / 60f));
            Assert.AreEqual(Vector3.zero, CameraMotion.Between(Vector3.zero, new Vector3(0, 0, 40), 1 / 60f));
        }
    }
}
