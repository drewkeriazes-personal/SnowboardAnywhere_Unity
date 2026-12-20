using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// The terrain shader's perf switches (<see cref="TerrainTerms"/>): Terrain.shader's `TERM_` bits are
    /// <see cref="TerrainTerm"/>'s, every one switches something, and the forward pass compiles with them on, which no shipped
    /// frame does, so only a perf run's player would show an error in a term's path.
    /// </summary>
    public sealed class TerrainTermsTests
    {
        const string ShaderPath = "Assets/Game/Terrain/Terrain.shader";

        static string Source => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), ShaderPath));

        /// <summary>SnowBump as the shader names it: TERM_SNOW_BUMP</summary>
        static string ShaderName(TerrainTerm t) => "TERM_" + Regex.Replace(t.ToString(), "(?<=[a-z])(?=[A-Z])", "_").ToUpperInvariant();

        [Test]
        public void TheShadersBitsAreTheEnums()
        {
            var defined = Regex.Matches(Source, @"#define (TERM_[A-Z_]+) \(1 << (\d+)\)").Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => 1 << int.Parse(m.Groups[2].Value));
            var terms = Enum.GetValues(typeof(TerrainTerm)).Cast<TerrainTerm>().Where(t => t != TerrainTerm.None).ToList();
            Assert.That(defined, Is.EquivalentTo(terms.ToDictionary(ShaderName, t => (int)t)), "one bit each, the same values");
        }

        [Test]
        public void EveryTermIsSwitched()
        {
            foreach (TerrainTerm t in Enum.GetValues(typeof(TerrainTerm)))
                if (t != TerrainTerm.None)
                    StringAssert.Contains($"TERM_ON({ShaderName(t)})", Source, $"{t} is read by the forward pass");
        }

        [TestCase("")]
        [TestCase("_MAIN_LIGHT_SHADOWS_CASCADE _SHADOWS_SOFT _SNOW_DEFORM")]
        public void TheForwardPassCompilesWithTheTermsSwitch(string with)
        {
            var keywords = with.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            var material = new Material(shader);
            try
            {
                foreach (string k in keywords.Append("_TERRAIN_TERMS")) material.EnableKeyword(k);
                ShaderUtil.CompilePass(material, material.FindPass("Forward"), true);
                var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == ShaderCompilerMessageSeverity.Error)
                    .Select(m => $"{m.line}: {m.message}").ToList();
                Assert.IsEmpty(errors, string.Join("\n", errors));
                Assert.IsTrue(shader.keywordSpace.FindKeyword("_TERRAIN_TERMS").isValid, "the keyword is declared");
            }
            finally { Object.DestroyImmediate(material); }
        }
    }
}
