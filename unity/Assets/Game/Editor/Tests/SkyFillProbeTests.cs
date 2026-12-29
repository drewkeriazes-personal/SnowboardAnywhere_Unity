using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Pack;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>The probe the shaders light shade with is the sky model's fill, turned to where the sun stands in the world.</summary>
    public sealed class SkyFillProbeTests
    {
        SkyRig _sky;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            _sky = SkyRig.Create(new PackMeta { LonLat = new[] { -106.35, 39.6 }, ZMin = 2475, ZMax = 3500 }, hour: 8);
            _sky.SetWeather(Cover.Off, false);
        }

        /// <summary>the tests after this one draw a clear day</summary>
        [TearDown] public void Empty() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);

        static Color Probe(Vector3 normal)
        {
            var got = new Color[1];
            RenderSettings.ambientProbe.Evaluate(new[] { normal }, got);
            return got[0];
        }

        void At(double hour)
        {
            _sky.Clock.SetTime(false, hour);
            _sky.ApplyClock();
        }

        Vector3 Slope(float tilt, float turned)
        {
            var toward = new Vector3(_sky.SunDir.x, 0, _sky.SunDir.z).normalized;
            float t = tilt * Mathf.Deg2Rad;
            return Quaternion.AngleAxis(turned, Vector3.up) * (Vector3.up * Mathf.Cos(t) + toward * Mathf.Sin(t));
        }

        [Test]
        public void ItIsTheModelsFillOnEverySide([Values(8, 12, 16)] double hour)
        {
            At(hour);
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Custom), "the probe is what is drawn");
            var l = _sky.Light;
            foreach (float tilt in new[] { 0f, 30, 70, 90, 140, 180 })
                foreach (float turned in new[] { 0f, 40, 90, 180, 250 })
                {
                    double u = Math.Cos(tilt * Math.PI / 180), flat = Math.Sin(tilt * Math.PI / 180);
                    double n = flat * Math.Cos(turned * Math.PI / 180), s = flat * Math.Sin(turned * Math.PI / 180);
                    Color got = Probe(Slope(tilt, turned));
                    for (int c = 0; c < 3; c++)
                    {
                        double sky = l.HemiColor[c] * l.HemiIntensity, ground = SkyLight.HemiGround[c] * l.HemiIntensity;
                        double want = (sky + ground) / 2 + (sky - ground) / 2 * u
                            + l.Side[c] * n + l.SideUp[c] * u * n + l.SideAcross[c] * (n * n - s * s);
                        Assert.That(got[c], Is.EqualTo(want / Math.PI).Within(1e-4), $"{tilt} steep, {turned} from the sun, {c}");
                    }
                }
        }

        [Test]
        public void TheWarmSideIsEastInTheMorningAndWestInTheAfternoon()
        {
            float Warmer() => Probe((Vector3.up + Vector3.right).normalized).r - Probe((Vector3.up + Vector3.left).normalized).r;
            At(8);
            Assert.That(Warmer(), Is.GreaterThan(0.03f), "east at 8");
            At(16);
            Assert.That(Warmer(), Is.LessThan(-0.03f), "west at 16");
        }

        [Test]
        public void SwitchedOffEverySideIsTheSameAndFlatSnowNeverMoves()
        {
            Color flat = Probe(Vector3.up);
            _sky.SkySides = false;
            var round = Enumerable.Range(0, 8).Select(i => Probe(Slope(50, i * 45)).r).ToArray();
            Assert.That(round.Max() - round.Min(), Is.LessThan(1e-5f));
            Assert.That(Probe(Vector3.up).r, Is.EqualTo(flat.r).Within(1e-5f));
            _sky.SkySides = true;
            Assert.That(Probe(Slope(50, 0)).r, Is.GreaterThan(Probe(Slope(50, 180)).r + 0.03f), "and back");
        }
    }
}
