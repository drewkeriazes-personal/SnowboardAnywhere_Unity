using System;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Buildings;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.RideSounds
{
    /// <summary>The birds, a lodge and the other riders as they are heard from the snow, through the shipped classes.</summary>
    static class MountainClip
    {
        const double Head = 2, Noon = 40, Night = -20;
        static readonly V3 North = new V3(0, 1, 0);

        /// <summary>a lodge 40 m by 25, its south wall on y 0, beside a run and a lift's bottom</summary>
        static LodgeSounds Lodge()
        {
            var f = new Features();
            var outline = new[] { new[] { -20.0, 0 }, new[] { 20.0, 0 }, new[] { 20.0, 25 }, new[] { -20.0, 25 } };
            f.Buildings.Add(new BuildingFeature { Name = "Clip Lodge", Points = outline });
            f.Runs.Add(new RunFeature { Name = "Clip Run", Points = new[] { new[] { -300.0, -12 }, new[] { 300.0, -14 } } });
            f.Lifts.Add(new LiftFeature { Name = "Clip Lift", Stations = new[] { new[] { 50.0, 0, 0 }, new[] { 50.0, 900, 300 } } });
            return new LodgeSounds(f);
        }

        public static void All(WorldTakes world, SoundTakes board, string output)
        {
            V3 Still(double t) => new V3(0, 0, Head);
            var kinds = new[]
            {
                (WorldSlot.Chickadee, Birds.ChickadeeLevel), (WorldSlot.Jay, Birds.JayLevel), (WorldSlot.Raven, Birds.RavenLevel),
            };
            foreach (var (slot, level) in kinds)
            {
                double next = 0.5; // each take in turn, to the left and the right, near and far
                int n = 0;
                WorldClip.Render($"bird-{slot.ToString().ToLowerInvariant()}", 24, Still, world, null, output, North, (t, w) =>
                {
                    if (t < next) return;
                    next += 3;
                    w.Hit(slot, new V3(n % 2 == 0 ? -25 : 40, 20, 8), level);
                    n++;
                });
            }
            Birds In(double canopy) => new Birds((x, y) => canopy, 3500, new[] { -106.4, 39.6 }, new Rng(5).next);
            foreach (bool riding in new[] { false, true })
            {
                var birds = In(1);
                WorldClip.Render(riding ? "forest-two-minutes-riding" : "forest-two-minutes", 120, Still, world,
                    riding ? board : null, output, North, (t, w) => birds.Step(1 / 60.0, Noon, 0, w));
            }
            var lodge = Lodge();
            var wall = lodge.Terraces[0];
            V3 Beside(double t) => wall + new V3(-15, -12, 0);
            WorldClip.Render("lodge-stand", 30, Beside, world, null, output, North, (t, w) => lodge.Step(Noon, 0, w));
            WorldClip.Render("lodge-stand-night", 15, Beside, world, null, output, North, (t, w) => lodge.Step(Night, 0, w));
            V3 Past(double t) => new V3(-120 + 12 * t, -14, Head);
            foreach (bool riding in new[] { false, true })
                WorldClip.Render(riding ? "lodge-pass-riding" : "lodge-pass", 20, Past, world, riding ? board : null, output,
                    new V3(1, 0, 0), (t, w) => lodge.Step(Noon, 0, w));
            foreach (bool riding in new[] { false, true })
            {
                var passing = new CrowdSounds();
                WorldClip.Render(riding ? "riders-pass-riding" : "riders-pass", 16, Still, world, riding ? board : null, output,
                    North, (t, w) => passing.Step(new[] { Rider(0, 4, 40 - 9 * t, true), Rider(1, -7, 85 - 9 * t, false) }, w));
            }
            Console.WriteLine($"the lodge's sounds stand at {wall.x:F0}, {wall.y:F0}");
        }

        static CrowdRider Rider(int id, double x, double y, bool skis) => new CrowdRider
            { Id = id, X = x, Y = y, Z = 0, Speed = 9, LeanMax = 0.5, Lean = 0.3 * Math.Sin(y / 5), Skis = skis };
    }
}
