using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>
    /// The rules of TS slowsigncheck.mjs on a real pack's features.json, with its labels and limits: signs on green and
    /// blue runs only, in the bottom quarter of their run, on few of the runs, clear of the lifts and buildings, and the
    /// same list every time. Its last rule (no static person near a sign) is PeopleCheckTests', where the plan lives.
    /// Needs the packs (SBA_PACKS); a missing pack is ignored.
    /// </summary>
    public sealed class SlowSignCheckTests
    {
        static string Json(string slug)
        {
            string f = Path.Combine(PackStream.DefaultPacksDir(), slug, "features.json");
            if (!File.Exists(f)) Assert.Ignore($"no {f} (set SBA_PACKS)");
            return File.ReadAllText(f);
        }

        static string Key(SlowSignSite s) =>
            $"{s.run}:{s.cx:R},{s.cy:R},{s.cz:R},{s.heading:R},{s.sx:R},{s.sy:R},{s.offset:R},{s.reason},{s.along:R},{s.length:R}";

        [TestCase("vail")]
        [TestCase("bigsky")]
        [TestCase("breckenridge")]
        public void SignSites(string slug)
        {
            string json = Json(slug);
            var f = Features.Parse(json);
            var sites = SlowSignSites.Sites(f, slug);
            var fails = new List<string>();
            TestContext.WriteLine($"{slug}: {sites.Count} signs on {f.Runs.Count} runs");
            foreach (var s in sites)
                TestContext.WriteLine($"  {s.name ?? "(unnamed)",-28} {s.difficulty,-13} {s.reason,-5} at " +
                    $"{s.along / s.length * 100:F0}% of {s.length:F0} m");

            var bad = sites.Where(s => !SlowSignSites.SLOW_DIFFICULTIES.Contains(s.difficulty)).ToList();
            if (bad.Count > 0) fails.Add($"green and blue only: {string.Join(", ", bad.Select(s => $"{s.name} ({s.difficulty})"))}");
            var high = sites.Where(s => s.along < (1 - SlowSignSites.LOWER_SHARE) * s.length - 1e-6).ToList();
            if (high.Count > 0) fails.Add($"bottom quarter of the run only: " +
                $"{string.Join(", ", high.Select(s => $"{s.name} at {s.along / s.length * 100:F0}%"))}");
            int runsWith = sites.Select(s => s.run).Distinct().Count();
            int qualifying = f.Runs.Count(r => !r.Area && SlowSignSites.SLOW_DIFFICULTIES.Contains(r.Difficulty));
            if (!(runsWith <= Math.Max(3,
                qualifying * 0.15))) fails.Add($"sparse: {runsWith} of {qualifying} green and blue ways have a sign");
            var ok = SlowSignSites.SignClear(f);
            var blocked = sites.Where(s => !ok(s.cx + s.sx * SlowSignSites.OFFSET, s.cy + s.sy * SlowSignSites.OFFSET)).ToList();
            if (blocked.Count > 0) fails.Add($"clear of lifts and buildings: {string.Join(", ", blocked.Select(s => s.name))}");
            var again = SlowSignSites.Sites(Features.Parse(json), slug).Select(Key);
            if (!again.SequenceEqual(sites.Select(Key))) fails.Add("deterministic: a second load gives another list");
            TestContext.WriteLine($"{runsWith} of {qualifying} green and blue ways have a sign");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
