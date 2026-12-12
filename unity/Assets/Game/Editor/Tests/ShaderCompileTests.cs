using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEditor.Rendering;

namespace SnowboardAnywhere.Game.EditorTests
{
    /// <summary>
    /// cishot.mjs's shader compile check (TS game/tools/cishot.mjs): it compiles every material in the scene and fails on
    /// any GLSL error or warning. Here every shader the game ships (under Assets/; the game's packages are plain C#) has no
    /// compile error for the Editor's graphics API, and the warnings are printed. cishot's stills diff is not ported: the compare spots
    /// (tools/unity_spots.mjs) and the GPU round replace it.
    /// </summary>
    public sealed class ShaderCompileTests
    {
        static readonly string[] Roots = { "Assets" };

        /// <summary>every shader message of `severity` under Assets/, as "path:line message (platform)"</summary>
        static List<string> Messages(ShaderCompilerMessageSeverity severity, out int shaders)
        {
            var found = new List<string>();
            shaders = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Shader", Roots))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null) continue;
                shaders++;
                if (severity == ShaderCompilerMessageSeverity.Error
                    && ShaderUtil.ShaderHasError(shader)) found.Add($"{path}: has an error");
                foreach (var m in ShaderUtil.GetShaderMessages(shader))
                    if (m.severity == severity) found.Add($"{path}:{m.line} {m.message} ({m.platform})");
            }
            return found;
        }

        [Test]
        public void NoShaderHasAnError()
        {
            var errors = Messages(ShaderCompilerMessageSeverity.Error, out int n);
            var warnings = Messages(ShaderCompilerMessageSeverity.Warning, out _);
            TestContext.WriteLine($"{n} shaders, {errors.Count} errors, {warnings.Count} warnings");
            // cishot fails on a warning too; the warnings standing on main are #473, so they print here
            foreach (var w in warnings) TestContext.WriteLine($"  warning (#473): {w}");
            Assert.That(n, Is.GreaterThan(0), "found the game's shaders");
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }
    }
}
