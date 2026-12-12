using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// Which tree draws go into URP's SSAO (DepthNormals) prepass (TreeBands.InSsaoPrepass), and the SSAO settings the
    /// rule leans on: nothing deeper than Falloff plus Radius moves a pixel's AO, so a draw that starts at PrepassReach
    /// can stay out while that holds out to PrepassMaxAngle off the view axis.
    /// </summary>
    public sealed class TreeSsaoPrepassTests
    {
        const float Reach = TreeBands.PrepassReach;

        [Test]
        public void OnHighOnlyTheFullCardsDrawTwice()
        {
            var (lod0, lod1) = TreeBands.Near(800, 800);
            var (near, mid) = TreeBands.Mid(lod0, 800, 300);
            Assert.IsTrue(TreeBands.InSsaoPrepass(near, Reach), "the full cards, from the camera");
            Assert.IsFalse(TreeBands.InSsaoPrepass(mid, Reach), "the one-quad cards, from 292.5 m");
            Assert.IsFalse(TreeBands.InSsaoPrepass(lod1, Reach), "the cones, from 780 m");
        }

        [Test]
        public void ConesFromTheCameraStayIn()
        {
            var (off, lod1) = TreeBands.Near(0, 288);
            var (near, mid) = TreeBands.Mid(off, 0, 300);
            Assert.IsTrue(TreeBands.InSsaoPrepass(lod1, Reach), "-lowgfx: LOD1 from the camera");
            Assert.IsFalse(TreeBands.InSsaoPrepass(near, Reach), "no LOD0 at all");
            Assert.IsFalse(TreeBands.InSsaoPrepass(mid, Reach), "no one-quad cards");
            var (low, lowCones) = TreeBands.Near(200, 280);
            Assert.IsTrue(TreeBands.InSsaoPrepass(low, Reach), "Low's cards");
            Assert.IsTrue(TreeBands.InSsaoPrepass(lowCones, Reach), "Low's cones, from 195 m");
        }

        [Test]
        public void TheRuleHoldsForTheRenderersSsao()
        {
            string asset = File.ReadAllText(Path.Combine(Application.dataPath, "Settings", "PC_Renderer.asset"));
            int at = asset.IndexOf("m_Name: ScreenSpaceAmbientOcclusion", StringComparison.Ordinal);
            Assume.That(at, Is.GreaterThanOrEqualTo(0), "no SSAO on the PC renderer: no prepass to keep trees out of");
            string ssao = asset.Substring(at);
            float Setting(string name) => float.Parse(Regex.Match(ssao, $@"\n\s+{name}: ([0-9.]+)").Groups[1].Value,
                System.Globalization.CultureInfo.InvariantCulture);
            Assert.AreEqual(1, Setting("Source"), "SSAO from depth and normals: the prepass this rule trims");
            float deepest = Setting("Falloff") + Setting("Radius");
            float eyeDepth = Reach * Mathf.Cos(TreeBands.PrepassMaxAngle * Mathf.Deg2Rad);
            Assert.Greater(eyeDepth, deepest,
                $"a tree {Reach} m off, {TreeBands.PrepassMaxAngle} degrees off axis, is deeper than SSAO reaches");
            // the widest view the game draws: the compare spots' 90 degree vertical FOV at 16:9, in a corner
            float corner = Mathf.Atan(Mathf.Tan(45 * Mathf.Deg2Rad) * Mathf.Sqrt(1 + 16f / 9 * (16f / 9))) * Mathf.Rad2Deg;
            Assert.Less(corner, TreeBands.PrepassMaxAngle, "the widest view's corner");
        }
    }
}
