using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.ParkCheck;
using SnowboardAnywhere.Sim;
using static SnowboardAnywhere.EngineFree.Tests.ParkCheckTests;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The park check with --questions: every line answered as the one-question command answers it alone.</summary>
    public sealed class ParkQuestionsTests
    {
        static (int Code, List<JObject> Answers, string Error) Ask(string pack, params string[] questions)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(string.Concat(questions.Select(q => q + "\n"))));
            int code = Command.Run(new[] { pack, "--questions" }, input, output, error);
            string[] lines = output.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            return (code, lines.Select(JObject.Parse).ToList(), error.ToString());
        }

        static (int Code, JObject Report) Alone(string pack, string question)
        {
            string list = Path.Combine(Path.GetTempPath(), "sba-parks-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(list, question);
                var output = new StringWriter();
                int code = Command.Run(new[] { pack, list }, Stream.Null, output, TextWriter.Null);
                return (code, JObject.Parse(output.ToString()));
            }
            finally { File.Delete(list); }
        }

        static void AreAsAlone(string pack, string[] questions)
        {
            var alone = questions.Select(q => Alone(pack, q)).ToList();
            var inOrder = Enumerable.Range(0, questions.Length);
            int[] asked = inOrder.Concat(inOrder.Reverse()).ToArray();
            var (code, answers, error) = Ask(pack, asked.Select(i => questions[i]).ToArray());
            Assert.That(answers.Count, Is.EqualTo(asked.Length), error);
            for (int k = 0; k < asked.Length; k++)
                Assert.That(JToken.DeepEquals(answers[k], alone[asked[k]].Report),
                    $"line {k}, question {asked[k]}\n{answers[k]}\nalone:\n{alone[asked[k]].Report}");
            Assert.That(code, Is.EqualTo(alone.Max(a => a.Code)));
        }

        /// <summary>
        /// the same spot with and without a jump above it, the next spot down, moguls, one that does not land and one that does not
        /// build: each on snow the others shaped and tiles they brought in
        /// </summary>
        [Test]
        public void EachQuestionIsAnsweredAsIfAskedAloneInAnyOrder()
        {
            var line = TestLine();
            var bumps = TestLine("Fall Line", onMoguls: true);
            AreAsAlone(Repo.PackDir("synth"), new[]
            {
                Parks(Jump("small", line[0]), Jump("medium", line[1])),
                Parks(Jump("medium", line[1])),
                Parks(Jump("large", line[2])),
                Parks(Jump("medium", bumps[1])),
                Parks(Jump("large", line[0], turn: 70)),
                Parks(Jump("small", line[1], turn: 180)),
            });
        }

        /// <summary>every line of the pack's parks by itself, then all of them: spots close together on real ground</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void APacksLinesAreAnsweredAsIfAskedAlone(string slug)
        {
            string dir = Repo.PackDir(slug);
            var block = JObject.Parse(File.ReadAllText(Path.Combine(dir, "features.json")))["parks"] as JObject;
            if (block == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var questions = new List<string>();
            var park = (JObject)block["parks"][0];
            foreach (var line in park["lines"])
            {
                var one = (JObject)park.DeepClone();
                one["lines"] = new JArray(line.DeepClone());
                questions.Add(new JArray(one).ToString(Newtonsoft.Json.Formatting.None));
            }
            questions.Add(new JArray(park).ToString(Newtonsoft.Json.Formatting.None));
            AreAsAlone(dir, questions.ToArray());
        }

        [Test]
        public void ABadQuestionGetsAnErrorLineAndTheNextIsAnswered()
        {
            string good = Parks(Jump("small", TestLine()[0])), pack = Repo.PackDir("synth");
            var (code, answers, _) = Ask(pack, good, "not json", "", "{\"season\":\"s\"}", good,
                "[{\"name\":\"P\",\"line\":[[0,0],[0,50]],\"lines\":[{\"features\":[{\"type\":\"jump\",\"at\":51}]}]}]", good);
            Assert.That(code, Is.EqualTo(2));
            Assert.That(answers.Select(a => a["error"] != null), Is.EqualTo(new[] { false, true, true, true, false, true, false }));
            foreach (var bad in answers.Where(a => a["error"] != null))
            {
                Assert.That((string)bad["error"], Is.Not.Empty);
                Assert.That(bad.Count, Is.EqualTo(1), "nothing that reads as an answer");
            }
            foreach (int again in new[] { 4, 6 }) Assert.That(JToken.DeepEquals(answers[again], answers[0]), answers[again].ToString());
        }

        [Test]
        public void ATileThatDoesNotDecodeFailsOnlyTheQuestionsThatNeedIt()
        {
            string dir = BarePack();
            try
            {
                var fine = PackReader.Load(dir).Fine;
                Directory.CreateDirectory(Path.GetDirectoryName(fine.TilePath(0, 0)));
                File.WriteAllText(fine.TilePath(1, 1), "not a png");
                string At(int tile)
                {
                    double x = fine.Meta.MinX + (tile + 0.5) * fine.Size, y = fine.Meta.MinY + (tile + 0.5) * fine.Size;
                    return Parks(FormattableString.Invariant($"{{\"type\":\"jump\",\"size\":\"small\",\"x\":{x},\"y\":{y},\"heading\":0}}"));
                }
                var (code, answers, _) = Ask(dir, At(1), At(5), At(1));
                Assert.That(code, Is.EqualTo(2));
                Assert.That(answers.Select(a => a["error"] != null), Is.EqualTo(new[] { true, false, true }));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void ThePacksPipeStandsOnceBesideEveryQuestionAndNamesKeepTheirAccents()
        {
            string dir = BarePack();
            try
            {
                File.WriteAllText(Path.Combine(dir, "features.json"),
                    "{\"parks\":{\"parks\":[],\"pipes\":[{\"name\":\"Pipe\",\"line\":[[0,0],[0,50]],\"heading\":0}]}}");
                const string park = "[{\"name\":\"Vall\u00e9e\",\"lines\":[]}]";
                var (code, answers, _) = Ask(dir, park, park, "{\"parks\":[],\"pipes\":[]}");
                Assert.That(code, Is.Zero);
                Assert.That(answers.Select(a => a["pipes"].Count()), Is.EqualTo(new[] { 1, 1, 0 }));
                Assert.That((string)answers[0]["parks"][0]["name"], Is.EqualTo("Vall\u00e9e"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void AnAnswerIsOutBeforeTheNextQuestionIsRead()
        {
            string dir = BarePack();
            try
            {
                var output = new StringWriter();
                var seen = new List<int>();
                using var input = new Turns(3, () => seen.Add(output.ToString().Count(c => c == '\n')));
                Assert.That(Command.Run(new[] { dir, "--questions" }, input, output, TextWriter.Null), Is.Zero);
                Assert.That(seen, Is.EqualTo(new[] { 0, 1, 2, 3 }), "answers out at each read");
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void NoQuestionsIsOkAndNoPackAnswersNone()
        {
            var none = Ask(Repo.PackDir("synth"));
            Assert.That((none.Code, none.Answers.Count), Is.EqualTo((0, 0)));
            var (code, answers, error) = Ask(Path.Combine(Path.GetTempPath(), "sba-no-such-pack"), "[]");
            Assert.That((code, answers.Count), Is.EqualTo((2, 0)));
            Assert.That(error, Does.Contain("could not check"));
        }

        /// <summary>what no answer shows when it goes wrong by under a millimetre</summary>
        [Test]
        public void ABootHasNoTileOrShapeOfTheRideBefore()
        {
            var pack = new LoadedPack(PackReader.Load(Repo.PackDir("synth")));
            var j = TestLine()[0];
            var ride = new ParkRide(pack, SnowboardAnywhere.Pack.Features.Parse("{\"parks\":{\"parks\":" + Parks(Jump("small", j)) + "}}"));
            ride.Build(ride.Parks.Jumps);
            Assert.That(pack.Pack.Fine.LoadedCount, Is.Positive);
            Assert.That(pack.Pack.Mask.Has(j.X, j.Y) && pack.Pack.Moguls.Has(j.X, j.Y));
            var again = pack.Boot();
            Assert.That(pack.Pack.Fine.LoadedCount, Is.Zero);
            Assert.That(pack.Pack.Mask.Has(j.X, j.Y) || pack.Pack.Moguls.Has(j.X, j.Y), Is.False);
            Assert.That(pack.Pack.Coarse.LoadedCount, Is.Positive, "a boot has the coarser sets");
            Assert.That(again.Ground.edits, Is.Null);
            Assert.That(again.Ground.treeLines, Is.Not.Null.And.SameAs(ride.Ground.treeLines));
        }

        /// <summary>synth's grids with none of its files: a pack that boots at once</summary>
        static string BarePack()
        {
            string dir = Repo.TempPack(), meta = Path.Combine(dir, "meta.json");
            var json = JObject.Parse(File.ReadAllText(meta));
            foreach (string key in new[] { "canopy", "cover", "treeLines" }) json.Remove(key);
            File.WriteAllText(meta, json.ToString());
            return dir;
        }

        /// <summary>a caller at the other end of a pipe: one question a read, and what it sees before each</summary>
        sealed class Turns : MemoryStream
        {
            int _left;
            readonly Action _look;

            public Turns(int questions, Action look) => (_left, _look) = (questions, look);

            public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

            public override int Read(Span<byte> to)
            {
                _look();
                if (_left-- <= 0) return 0;
                Encoding.UTF8.GetBytes("[]\n").CopyTo(to);
                return 3;
            }
        }
    }
}
