using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.SignPlan
{
    /// <summary>
    /// The command line: the answer on stdout and nothing else there, messages on stderr. 0: answered, also when some signs have
    /// no place; 2: it could not. What it needs beside the pack is in its own folder, so it runs from anywhere.
    /// </summary>
    public static class Command
    {
        const string Usage = "usage: SignPlan <pack folder> [fixes.json]\n"
            + "       fixes.json: { \"<sign id>\": { \"x\", \"y\", \"heading\", \"hide\" } }";

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            if (args.Length < 1 || args.Length > 2)
            {
                error.WriteLine(Usage);
                return 2;
            }
            try
            {
                var fixes = args.Length > 1
                    ? JsonConvert.DeserializeObject<Dictionary<string, TrailSignFix>>(File.ReadAllText(args[1]))
                        ?? throw new JsonSerializationException($"{args[1]} is empty")
                    : new Dictionary<string, TrailSignFix>();
                string here = AppContext.BaseDirectory;
                var pack = PackReader.Load(args[0], PackFormats.Load(here));
                pack.LoadAllTiles();
                var gates = TrialSigns.Layout(Courses.buildCourses(pack.Features, PackContract.Load(here).Course));
                var plan = Planner.Plan(pack.Features, pack.Meta.Slug, new PackGround(pack), TrailSignPlace.KeepOut(pack.Meta, gates),
                    SignFont.Parse(File.ReadAllText(Path.Combine(here, "SignFont.json"))), fixes);
                output.Write(plan.Json() + "\n");
                Say(pack.Meta, plan, error);
                return 0;
            }
            // whatever is wrong, the caller goes on without signs: one code for it, and the reason
            catch (Exception e)
            {
                bool expected = e is IOException || e is InvalidDataException || e is JsonException || e is UnauthorizedAccessException;
                error.WriteLine("could not plan the signs: " + (expected ? e.Message : e.ToString()));
                return 2;
            }
        }

        static void Say(PackMeta meta, PlannedSigns plan, TextWriter error)
        {
            static string Tally<T>(IEnumerable<T> of) =>
                string.Join(", ", of.GroupBy(o => o).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));
            var (signs, left) = (plan.TrailSigns.Signs, plan.TrailSigns.Left);
            error.WriteLine($"{meta.Slug} {meta.Build}: {signs.Count} signs ({Tally(signs.Select(s => s.Reason))}), "
                + $"{signs.Sum(s => s.Panels.Count)} panels; {plan.Runs.Signed} of {plan.Runs.Named} named runs are on one");
            foreach (var s in left) error.WriteLine($"{s.Why}: {s.Id}");
            foreach (string id in plan.UnknownFixes) error.WriteLine($"no sign to fix: {id}");
        }
    }
}
