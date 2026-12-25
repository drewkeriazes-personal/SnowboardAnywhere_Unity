using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// The ambient occlusion switch (-ao): the pipeline's renderers are in the enum's order and differ in nothing else, and
    /// with each the trees' occlusion still hides what stands behind the front rows, at 4x MSAA as the game draws.
    /// </summary>
    public sealed class TreeOcclusionAoTests
    {
        const string Settings = "Assets/Settings/";

        [Test]
        public void TheRenderersAreInTheSwitchsOrderAndDifferOnlyInTheirOcclusion()
        {
            var list = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(Settings + "PC_RPAsset.asset"))
                .FindProperty("m_RendererDataList");
            var names = new string[list.arraySize];
            for (int i = 0; i < names.Length; i++) names[i] = list.GetArrayElementAtIndex(i).objectReferenceValue.name;
            Assert.That(names, Is.EqualTo(new[] { "PC_Renderer", "PC_RendererNoAo", "PC_RendererDepthAo" }));
            Assert.That((int)AmbientOcclusion.Normals, Is.EqualTo(0));
            Assert.That((int)AmbientOcclusion.Off, Is.EqualTo(1));
            Assert.That((int)AmbientOcclusion.Depth, Is.EqualTo(2));

            string now = Text(names[0]), off = Text(names[1]), depth = Text(names[2]);
            Assert.That(Renderer(off), Is.EqualTo(Renderer(now)), "no occlusion");
            Assert.That(Renderer(depth), Is.EqualTo(Renderer(now)), "from depth");
            Assert.That(off, Does.Not.Contain("ScreenSpaceAmbientOcclusion"));
            // before the opaques URP would run a depth prepass for it, which draws the trees twice all the same
            Assert.That(depth, Does.Match(@"AfterOpaque: 1\s+Source: 0"));
            Assert.That(Occlusion(depth), Is.EqualTo(Occlusion(now)), "the same strength and reach");
        }

        static string Text(string renderer) =>
            System.IO.File.ReadAllText(Settings + renderer + ".asset").Replace("\r\n", "\n");

        /// <summary>the renderer's own settings: its name and its list of features aside</summary>
        static string Renderer(string asset) =>
            Regex.Replace(Regex.Split(asset, "--- !u!114 &7833122117494664109")[0],
                @"  m_Name: \w+\n|  m_RendererFeatures:(?s:.*?)(?=  m_UseNative)", "").TrimEnd();

        static string Occlusion(string asset) =>
            Regex.Replace(asset.Substring(asset.IndexOf("m_Name: ScreenSpaceAmbientOcclusion", System.StringComparison.Ordinal)),
                @"\s+(AfterOpaque|Source): \d", "").TrimEnd();

        /// <summary>Mid-Vail Wildwood looking east, the dense stand: on the GPU, needs packs/vail</summary>
        [Test]
        public void TheTreesOcclusionHidesAsManyUnderEach() =>
            TreeOcclusionTests.AtWildwood(78.5, 11.7, 75, (cam, trees, rt) =>
            {
                long usual = 0, usualDiffer = 0;
                foreach (var ao in new[] { AmbientOcclusion.Normals, AmbientOcclusion.Off, AmbientOcclusion.Depth })
                {
                    GraphicsApply.SetAo(cam, ao);
                    trees.occlusion = false;
                    var all = TreeSsaoPrepassGpuTests.Shoot(cam, rt, trees, out long[] drawnAll);
                    trees.occlusion = true;
                    var culled = TreeSsaoPrepassGpuTests.Shoot(cam, rt, trees, out long[] drawn);
                    long differ = TreeOcclusionTests.Differ(all, culled);
                    Object.DestroyImmediate(all); Object.DestroyImmediate(culled);
                    TestContext.WriteLine($"{ao}: LOD0 {drawnAll[0]} without the test, {drawn[0]} with it; {differ} pixels differ");
                    if (ao == AmbientOcclusion.Normals) (usual, usualDiffer) = (drawn[0], differ);
                    Assert.That(drawn[0], Is.LessThan(drawnAll[0] * 0.75), $"{ao}: LOD0 trees behind the front rows are skipped");
                    Assert.That(drawn[0], Is.EqualTo(usual).Within(2).Percent, $"{ao}: as many as today");
                    Assert.That(differ, Is.LessThanOrEqualTo(usualDiffer + 10), $"{ao}: no more pixels missed than today");
                }
            }, samples: 4);
    }
}
