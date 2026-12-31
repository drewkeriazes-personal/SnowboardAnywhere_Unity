using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.SignPlan;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A real pack's signs twice: as the game's own classes stand them, and as the tool plans them. Worked out once for every test
    /// that asks, as a pack's heights and trees take most of a minute; the tiles are let go of.
    /// </summary>
    sealed class PackSigns
    {
        static readonly ConcurrentDictionary<string, Lazy<PackSigns>> Made = new ConcurrentDictionary<string, Lazy<PackSigns>>();

        public readonly PackMeta Meta;
        public readonly Features Features;
        public readonly SignTrees Trees;
        public readonly BowlWays Bowls;
        /// <summary>the signs a tree partly covers</summary>
        public readonly IReadOnlyList<string> Partly;
        /// <summary>each sign the rule asks for: whether its ground was there to ask, and its place (null: none)</summary>
        public readonly List<(TrailSignSite site, bool ready, TrailSignSpot? spot)> Own = new List<(TrailSignSite, bool, TrailSignSpot?)>();
        /// <summary>the same places found one try a frame, and the ones a tree partly covers</summary>
        public readonly List<TrailSignSpot?> Stepped = new List<TrailSignSpot?>();
        public readonly IReadOnlyList<string> SteppedPartly;
        /// <summary>the plan, and the same with no bowl known</summary>
        public readonly PlannedSigns Plan, Bowlless;

        /// <summary>ignores the test when the pack is not there</summary>
        public static PackSigns Of(string slug)
        {
            string dir = Repo.PackDir(slug);
            return Made.GetOrAdd(slug, _ => new Lazy<PackSigns>(() => new PackSigns(dir, slug))).Value;
        }

        PackSigns(string dir, string slug)
        {
            var pack = PackReader.Load(dir);
            foreach (var heights in pack.Sets) heights.LoadAll();
            pack.Mask?.LoadAll();
            (Meta, Features) = (pack.Meta, pack.Features);
            var font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));
            var ground = new PackGround(pack);
            var keepOut = TrailSignPlace.KeepOut(Meta, TrialSigns.Layout(Courses.buildCourses(Features, Repo.Contract.Course))).ToList();
            // as TrailSigns stands them when the pack has none
            Bowls = BowlWays.Of(pack);
            var sites = TrailSignSites.Of(Features, Bowls);
            Trees = SignTrees.Near(pack, Repo.Contract, sites);
            var place = new TrailSignPlace(Features, slug, ground, keepOut, Trees);
            double Wide(TrailSignSite site) => new TrailSignKit(site.Panels, site.Stations[0].Comes, font).Wide;
            foreach (var site in sites)
            {
                bool ready = place.Find(site, Wide(site), null, out var spot);
                Own.Add((spot is TrailSignSpot at ? place.WithBowls(site, at, Wide) : site, ready, spot));
            }
            Partly = place.Partly;
            var steps = new TrailSignPlace(Features, slug, ground, keepOut, Trees);
            double time = 0;
            foreach (var site in sites)
            {
                TrailSignSpot? spot;
                while (steps.Step(site, Wide(site), () => time++, out spot) == TrailSignStep.Looking) { }
                Stepped.Add(spot);
            }
            SteppedPartly = steps.Partly;
            Plan = Planner.Plan(Features, slug, ground, keepOut, font, new Dictionary<string, TrailSignFix>(), _ => Trees,
                bowls: () => Bowls);
            Bowlless = Planner.Plan(Features, slug, ground, keepOut, font, new Dictionary<string, TrailSignFix>(), _ => Trees);
        }
    }
}
