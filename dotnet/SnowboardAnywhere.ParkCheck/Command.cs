using System;
using System.IO;
using Newtonsoft.Json;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.ParkCheck
{
    /// <summary>
    /// The command line: the report on stdout and nothing else there, messages on stderr. 0: everything asked for builds and
    /// lands; 1: something does not; 2: it could not check.
    /// </summary>
    public static class Command
    {
        const string Usage = "usage: park-check <pack folder> [candidates.json]";

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            if (args.Length < 1 || args.Length > 2)
            {
                error.WriteLine(Usage);
                return 2;
            }
            try
            {
                var pack = PackReader.Load(args[0], PackFormats.Load(AppContext.BaseDirectory));
                var parks = pack.Features.Parks;
                if (args.Length > 1) parks = Candidates.Parse(File.ReadAllText(args[1]), parks);
                if (parks == null) error.WriteLine($"the {pack.Meta.Slug} pack has no parks in it");
                var log = TextWriter.Synchronized(error); // tiles are read on worker threads
                var report = Checker.Check(pack, parks, args.Length > 1, log.WriteLine);
                output.WriteLine(report.Json());
                return report.Ok ? 0 : 1;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException)
            {
                error.WriteLine("could not check: " + e.Message);
                return 2;
            }
        }
    }
}
