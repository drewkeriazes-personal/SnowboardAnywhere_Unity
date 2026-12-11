using System;
using System.IO;
using System.Net.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>The shipped contract copy: in step with MapPacker's main, and read strictly.</summary>
    public class PackContractTests
    {
        const string MainUrl =
            "https://raw.githubusercontent.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere/main/contract/pack-contract.json";

        static string Folder => TestContext.CurrentContext.TestDirectory;

        static string CopyText() => File.ReadAllText(Path.Combine(Folder, PackContract.RelativePath));

        /// <summary>CI fails when the copy differs from MapPacker's main; offline it fails on CI and skips elsewhere</summary>
        [Test]
        public void CopyMatchesMapPackerMain()
        {
            string main;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                main = http.GetStringAsync(MainUrl).GetAwaiter().GetResult();
            }
            catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException)
            {
                string why = $"can't read {MainUrl}: {e.Message}";
                if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") Assert.Fail(why);
                Assert.Ignore(why);
                return;
            }
            Assert.That(JToken.DeepEquals(JToken.Parse(CopyText()), JToken.Parse(main)), Is.True,
                $"the copy differs from {MainUrl}: run node tools/sync_contract.mjs and commit it");
        }

        [Test]
        public void ShippedCopyLoads()
        {
            var c = PackContract.Load(Folder);
            Assert.That(c.Species.CrownRatio.Count, Is.EqualTo(c.Species.Names.Count), "a crown ratio per species name");
            Assert.That(c.Species.DrawnClamp.Count, Is.EqualTo(2), "drawnClamp is [min, max]");
            Assert.That(c.LiftTowers.IsGondola(c.LiftTowers.GondolaTypes[0]), Is.True);
            Assert.That(c.LiftTowers.IsGondola("chair_lift"), Is.False);
        }

        [Test]
        public void MissingKeyFailsAtLoad()
        {
            var o = JObject.Parse(CopyText());
            o.Remove("liftTowers");
            var e = Assert.Throws<JsonSerializationException>(() => PackContract.Parse(o.ToString()));
            StringAssert.Contains("liftTowers", e.Message);
        }

        [Test]
        public void UnknownKeyIsIgnored()
        {
            var o = JObject.Parse(CopyText());
            o["somethingNew"] = 3;
            Assert.That(PackContract.Parse(o.ToString()).WidthStep, Is.EqualTo((int)o["widthStep"]));
        }

        static PackMeta Meta(string more) => PackMeta.Parse("{\"zRange\": [0, 1]" + more + "}");

        /// <summary>no key: the contract's default; `null`: none (no snow-ghost band); a number: that number</summary>
        [Test]
        public void TreelineOf()
        {
            var c = PackContract.Load(Folder);
            Assert.That(c.TreelineOf(Meta("")), Is.EqualTo(c.DefaultTreeline));
            Assert.That(c.TreelineOf(Meta(", \"treeline\": null")), Is.Null);
            Assert.That(c.TreelineOf(Meta(", \"treeline\": 2900.5")), Is.EqualTo(2900.5));
        }
    }
}
