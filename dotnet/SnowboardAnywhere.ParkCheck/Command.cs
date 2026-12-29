using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.ParkCheck
{
    /// <summary>
    /// The command line: the report on stdout and nothing else there, messages on stderr. 0: everything asked for builds and
    /// lands; 1: something does not; 2: it could not check. With --questions the same over all of them.
    /// </summary>
    public static class Command
    {
        const string Questions = "--questions";
        const string Usage = "usage: park-check <pack folder> [candidates.json]\n" +
            "       park-check <pack folder> " + Questions +
            "   (a candidates.json on each line of stdin, a report on each line of stdout)";

        public static int Run(string[] args, Stream input, TextWriter output, TextWriter error)
        {
            if (args.Length < 1 || args.Length > 2)
            {
                error.WriteLine(Usage);
                return 2;
            }
            try
            {
                var pack = new LoadedPack(PackReader.Load(args[0], PackFormats.Load(AppContext.BaseDirectory)));
                if (args.Length > 1 && args[1] == Questions) return Answer(pack, input, output);
                var parks = pack.Pack.Features.Parks;
                if (args.Length > 1) parks = Candidates.Parse(File.ReadAllText(args[1]), parks);
                if (parks == null) error.WriteLine($"the {pack.Pack.Meta.Slug} pack has no parks in it");
                var report = Checker.Check(pack, parks, args.Length > 1);
                output.WriteLine(report.Json());
                return report.Ok ? 0 : 1;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
            {
                error.WriteLine("could not check: " + e.Message);
                return 2;
            }
        }

        /// <summary>a line out for each line in, as soon as it is worked out: a caller may choose its next question by the answer</summary>
        static int Answer(LoadedPack pack, Stream input, TextWriter output)
        {
            pack.Boot(); // a pack that can't be read is no answer to anything
            int code = 0;
            // not Console.In: its code page would garble a park's accents
            using var questions = new StreamReader(input, Encoding.UTF8);
            while (questions.ReadLine() is string question)
            {
                string answer;
                try
                {
                    var report = Checker.Check(pack, Candidates.Parse(question, pack.Pack.Features.Parks), true);
                    answer = report.Json(Formatting.None);
                    if (!report.Ok) code = Math.Max(code, 1);
                }
                catch (Exception e) // whatever is wrong with one question, the rest are answered
                {
                    answer = Report.ErrorJson(e.Message);
                    code = 2;
                }
                output.WriteLine(answer);
                output.Flush();
            }
            return code;
        }
    }
}
