using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The SSAO settings that TreeBands.InSsaoPrepass leans on (its draws: dotnet TreeBandsTests): nothing deeper than
    /// Falloff plus Radius moves a pixel's AO, so a draw that starts at PrepassReach can stay out while that holds out to
    /// PrepassMaxAngle off the view axis, and a tree wholly deeper than SsaoDepth can leave any draw's prepass.
    /// </summary>
    public sealed class TreeSsaoPrepassTests
    {
        const float Reach = TreeBands.PrepassReach;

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
            // a pixel's half-precision depth rounds by 0.0625 m at 100 m (SSAO.hlsl's halfLinearDepth), the sample's by as much
            Assert.GreaterOrEqual(TreeBands.SsaoDepth, deepest + 0.5f, "SsaoDepth: Falloff plus Radius and the half-precision margin");
        }
    }
}
