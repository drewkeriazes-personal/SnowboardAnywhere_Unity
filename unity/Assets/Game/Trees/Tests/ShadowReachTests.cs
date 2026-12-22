using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// ShadowReach's box test, which the tree cull runs on each cell (and TreeCull.compute per tree): an eye at the origin
    /// looking north (+z) with a 60 degree view at 16:9; a box behind it, beside it or across its edge, and the sun's
    /// travel direction deciding whether the box's shadow can reach the view.
    /// </summary>
    public sealed class ShadowReachTests
    {
        const float Pad = 2;
        Camera cam;
        readonly Plane[] planes = new Plane[6];

        [SetUp]
        public void SetUp()
        {
            cam = new GameObject("eye", typeof(Camera)).GetComponent<Camera>();
            cam.fieldOfView = 60;
            cam.aspect = 16f / 9;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 20000;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(cam.gameObject);

        static Vector4 Sun(float x, float y, float z) { var d = new Vector3(x, y, z).normalized; return new Vector4(d.x, d.y, d.z, Pad); }

        static readonly Bounds Behind = new Bounds(new Vector3(0, 0, -60), new Vector3(10, 20, 10));

        [Test]
        public void ABoxBehindTheEyeCastsIntoTheViewWithTheSunBehind() =>
            Assert.IsTrue(ShadowReach.Reaches(planes, Behind, Sun(0, -0.5f, 1)));

        [Test]
        public void ABoxBehindTheEyeIsDroppedWithTheSunInFront() =>
            Assert.IsFalse(ShadowReach.Reaches(planes, Behind, Sun(0, -0.5f, -1)));

        [Test]
        public void ASunAlongThePlaneKeepsTheShadowOutside() =>
            Assert.IsFalse(ShadowReach.Reaches(planes, Behind, Sun(0, -1, 0)));

        [Test]
        public void ASunUnderTheHorizonFollowsTheSameRule()
        {
            Assert.IsTrue(ShadowReach.Reaches(planes, Behind, Sun(0, 0.5f, 1)));
            Assert.IsFalse(ShadowReach.Reaches(planes, Behind, Sun(0, 0.5f, -1)));
        }

        [Test]
        public void ABoxJustOutsideASideIsKeptWithinTheFilterReach()
        {
            // the left plane through the eye: a point at depth 100 is on it at x = -100 * tan(hfov / 2)
            float half = Mathf.Atan(Mathf.Tan(30 * Mathf.Deg2Rad) * cam.aspect);
            var left = planes[0];
            var onEdge = new Vector3(-100 * Mathf.Tan(half), 0, 100);
            var outward = -left.normal;
            var size = Vector3.one * 2;
            // how far the unit box's corner reaches toward the plane
            float support = Mathf.Abs(left.normal.x) + Mathf.Abs(left.normal.y) + Mathf.Abs(left.normal.z);
            var away = Sun(-1, -0.3f, 0); // the shadow travels west, away from the view
            Bounds Out(float by) => new Bounds(onEdge + outward * (support + by), size);
            Assert.IsTrue(ShadowReach.Reaches(planes, Out(Pad - 0.1f), away), "inside the reach");
            Assert.IsFalse(ShadowReach.Reaches(planes, Out(Pad + 0.1f), away), "past it");
        }

        [Test]
        public void ABoxAcrossThePlaneIsKept() =>
            Assert.IsTrue(ShadowReach.Reaches(planes, new Bounds(Vector3.zero, Vector3.one * 40), Sun(0, -0.5f, -1)));

        [Test]
        public void NoSunKeepsEveryCaster()
        {
            var urp = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            var sun = new GameObject("sun", typeof(Light)).GetComponent<Light>();
            try
            {
                Assert.AreEqual(ShadowReach.KeepAll, ShadowReach.Of(null, cam, urp), "no sun");
                sun.shadows = LightShadows.None;
                Assert.AreEqual(ShadowReach.KeepAll, ShadowReach.Of(sun, cam, urp), "a sun that casts no shadows");
                Assert.IsTrue(ShadowReach.Reaches(planes, Behind, ShadowReach.KeepAll));
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(30, 0, 0);
                var reach = ShadowReach.Of(sun, cam, urp);
                Assert.That(((Vector3)reach - sun.transform.forward).magnitude, Is.LessThan(1e-5f), "the way the light travels");
                Assert.Greater(reach.w, 0);
            }
            finally { Object.DestroyImmediate(sun.gameObject); Object.DestroyImmediate(urp); }
        }

        [Test]
        public void TheFilterReachIsFiveTexelsOfTheWidestCascade()
        {
            // 460 m at 60 degrees and 16:9: the corner is 460 * sqrt(1 + 1/3 * (1 + 256/81)) = 702 m away
            float corner = 460 * Mathf.Sqrt(1 + 1f / 3 * (1 + 256f / 81));
            Assert.AreEqual(5 * 2 * corner / 2048, ShadowReach.FilterReach(460, 60, 16f / 9, 2048, 1), 1e-3f);
            Assert.AreEqual(5 * 2 * corner / 2048, ShadowReach.FilterReach(460, 60, 16f / 9, 4096, 4), 1e-3f, "4 cascades: half tiles");
        }
    }
}
