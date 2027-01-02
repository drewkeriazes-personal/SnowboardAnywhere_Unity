using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Everything lit out of doors reads the mountains' shade (docs/dev/sky.md), or it stands bright in a dark bowl. Read from
    /// the assets: which shader each material in the game has, and whether a shader that takes the sun takes the shade too.
    /// </summary>
    public sealed class OutdoorLightTests
    {
        static readonly string Game = Path.Combine(Repo.Assets, "Game");

        /// <summary>shaders that take the sun and leave the mountains' shade out, and why</summary>
        static readonly Dictionary<string, string> Unshaded = new Dictionary<string, string>
        {
            ["LiftGlass.shader"] = "see-through glass: a tint and a glint",
            ["GhostBody.shader"] = "a ghost glows",
            ["GhostGlow.shader"] = "a ghost glows",
            ["GearRoomLit.shader"] = "indoors: its lamps and the window light it, never the sun",
        };

        static readonly Regex TakesSun = new Regex(@"\b(GetMainLight|UniversalFragmentPBR|UniversalFragmentBlinnPhong|_MainLightColor)\b");
        static readonly Regex TakesShade = new Regex(@"\bMountain(Sun|Snow|Shaded)\s*\(");
        static readonly Regex Include = new Regex(@"#include(?:_with_pragmas)?\s+""([^""]+)""");
        static readonly Regex Comment = new Regex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline);

        /// <summary>the game's own files: no tests, and no Editor folders, whose tools light their scenes themselves</summary>
        static IEnumerable<string> Files(string pattern) =>
            Directory.EnumerateFiles(Game, pattern, SearchOption.AllDirectories)
                .Where(f => !Regex.IsMatch(f, @"[\\/](Editor|Tests|PlayTests|PlayModeTests|Bench|Harness)[\\/]"));

        static string Code(string file) => Comment.Replace(File.ReadAllText(file), "");

        [Test]
        public void EveryMaterialHasAShaderOfTheGames()
        {
            var ours = new HashSet<string>(Files("*.shader").Select(f => Guid(File.ReadAllText(f + ".meta"))));
            var stock = Files("*.mat").Where(f => !ours.Contains(Guid(File.ReadAllText(f), "m_Shader: "))).Select(Path.GetFileName);
            Assert.That(stock, Is.Empty,
                "a material on a stock shader keeps the full sun in the mountains' shade: use OutdoorLit.shader");
        }

        static string Guid(string text, string after = "")
        {
            var m = Regex.Match(text, Regex.Escape(after) + @".*?guid: ([0-9a-f]{32})");
            Assert.That(m.Success, $"no guid after '{after}'");
            return m.Groups[1].Value;
        }

        [Test]
        public void EveryShaderThatTakesTheSunTakesTheMountainsShade()
        {
            var bright = Files("*.shader").Where(f => Uses(f, TakesSun) && !Uses(f, TakesShade)).Select(Path.GetFileName).ToList();
            Assert.That(bright, Is.EquivalentTo(Unshaded.Keys),
                "a new lit shader multiplies its sun by MountainSun, or is named here with why");
        }

        /// <summary>the shader, or a file of the game's it includes, has it; the horizon's own file only defines it</summary>
        static bool Uses(string file, Regex what)
        {
            if (Path.GetFileName(file) == "TerrainHorizon.hlsl") return false;
            string code = Code(file);
            return what.IsMatch(code) || Include.Matches(code).Select(m => Included(file, m.Groups[1].Value))
                .Any(f => f != null && Uses(f, what));
        }

        /// <summary>null for a file of Unity's</summary>
        static string Included(string from, string path)
        {
            if (path.StartsWith("Packages/", StringComparison.Ordinal)) return null;
            string file = path.StartsWith("Assets/", StringComparison.Ordinal)
                ? Path.Combine(Repo.Root, "unity", path) : Path.Combine(Path.GetDirectoryName(from), path);
            return File.Exists(file) ? file : null;
        }

        [Test]
        public void NoCodeMakesAMaterialFromAStockLitShader()
        {
            const string stock = @"Shader\.Find\(\s*""Universal Render Pipeline/(Lit|Simple Lit|Complex Lit|Baked Lit)""";
            var found = Files("*.cs").Where(f => Regex.IsMatch(Code(f), stock)).Select(Path.GetFileName);
            Assert.That(found, Is.Empty,
                "clone PropLit.mat or RiderLit.mat: a player strips a shader only code names, and it has no shade");
        }
    }
}
