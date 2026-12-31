using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// Each news file (news/README.md) as the game reads it: its button does what the file says, and the rows, options and keys
    /// it names exist. The words are tools/release/whats_new.mjs --check's.
    /// </summary>
    public class NewsFileTests
    {
        readonly Game.UI.Settings _settings = Game.UI.Settings.Defaults();

        /// <summary>a file or folder of the repo, from the tests' own folder up</summary>
        internal static string Find(params string[] path)
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string at = Path.Combine(path.Prepend(d.FullName).ToArray());
                if (File.Exists(at) || Directory.Exists(at)) return at;
            }
            throw new FileNotFoundException($"no {Path.Combine(path)} above the test directory");
        }

        static IEnumerable<string> Files() =>
            Directory.GetFiles(Find("news"), "*.json", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension);

        [TestCaseSource(nameof(Files))]
        public void ItsButtonIsOneTheGameHas(string id)
        {
            string path = Directory.GetFiles(Find("news"), id + ".json", SearchOption.AllDirectories).Single();
            var file = JObject.Parse(File.ReadAllText(path));
            var page = new JObject { ["releases"] = new JArray(new JObject { ["news"] = new JArray(file) }) };
            var release = FunList.Read(page.ToString()).Releases.Single();
            var e = release.Cards.Concat(release.Small).Single();
            Assert.AreEqual((string)file["does"], e.Does?.ToString().ToLowerInvariant());
            Assert.AreEqual((string)file["then"] ?? "nothing", e.Then.ToString().ToLowerInvariant());

            foreach (string action in e.Actions) Assert.IsNotEmpty(_settings.keys(action), $"no action '{action}', or it comes with no key");
            Assert.DoesNotThrow(() => string.Format(e.KeyWords, e.Actions.ToArray()), "a {n} for a key it does not name");
            if (e.Needs != null) Assert.NotNull(SettingsRows.ById(e.Needs), e.Needs);
            if (e.Does != FunDoes.Switch) return;
            var row = SettingsRows.ById(e.Row);
            Assert.NotNull(row, e.Row);
            if (row.opts == null) return;
            foreach (object value in new[] { e.On, e.Off, e.AlsoOn ?? e.On })
                Assert.GreaterOrEqual(SettingsRows.IndexOf(row.opts(_settings), value), 0, $"{e.Row} offers no '{value}'");
        }
    }
}
