using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS climb check (game/tools/climbcheck.mjs, BUG-112): on foot straight up exact planes in powder, the
    /// uphill pace does not stack to nothing, sprint helps, steeper is slower, and past CRAWL_MAX you slip back.
    /// </summary>
    public class ClimbCheckTests
    {
        const double FT = 0.3048, IN = 0.0254;

        struct Climb { public double gain, depth, crawl, sprinted; }

        /// <summary>on foot facing up a `deg` plane, forward (and sprint) held for `T` s; `powder`: under trees with 0.3 of new snow</summary>
        static Climb climb(double deg, double T, bool sprint = false, bool powder = true)
        {
            var r = new Rider(new PlaneGround(-deg), null); // rising toward +y: heading 0 walks straight up it
            r.Surface.Groomed = powder ? 0 : 1; r.Surface.Canopy = powder ? 0.6 : 0;
            r.SnowWorld.newSnow = powder ? 0.3 : 0;
            r.Reset(0, 0, 0);
            r.IsOnFoot = true;
            var inp = new Input { Tuck = true, Grab = sprint };
            double z0 = r.Pack.groundHeight(r.X, r.Y), t = 0, crawl = 0, sprinted = 0;
            while (t < T)
            {
                r.Update(DT, inp); t += DT;
                if (r.Crawling) crawl += DT;
                if (r.Sprinting) sprinted += DT;
            }
            return new Climb { gain = r.Z - z0, depth = r.Snow.depth, crawl = crawl, sprinted = sprinted };
        }

        static string m(double v) => $"{f(v)} m ({f(v / FT, 1)} ft)";

        [Test]
        public void ScrambleUpPowder()
        {
            Climb walk42 = climb(42, 5), sprint42 = climb(42, 5, sprint: true);
            TestContext.WriteLine($"42 deg, {f(walk42.depth / IN, 1)} in of powder, 5 s: forward {m(walk42.gain)} (scrambling {f(walk42.crawl, 1)} s), with sprint {m(sprint42.gain)} (sprinting {f(sprint42.sprinted, 1)} s)");
            check("42 deg in 11 in of powder: 5 s forward gains at least 1.5 m", Math.Abs(walk42.depth / IN - 11) < 0.5 && walk42.crawl > 4 && walk42.gain >= 1.5, $"{m(walk42.gain)}, {f(walk42.depth / IN, 1)} in, scrambling {f(walk42.crawl, 1)} s");
            check("sprint speeds up the scramble and drains stamina", sprint42.gain > walk42.gain * 1.2 && sprint42.sprinted > 2, $"{m(sprint42.gain)} vs {m(walk42.gain)}, sprinting {f(sprint42.sprinted, 1)} s");
            var clip = climb(41.5, 9);
            check("the clip: 9 s at 41.5 deg in powder gains at least 10 ft", clip.gain >= 10 * FT, m(clip.gain));
        }

        [Test]
        public void SteeperIsSlower()
        {
            Climb easy = climb(37, 5, powder: false), hard = climb(44, 5, powder: false);
            double e = easy.gain / Math.Tan(37 * D), h = hard.gain / Math.Tan(44 * D);
            check("steeper is still slower: 37 deg beats 44 deg on groomed", e > h * 1.2, $"ground pace {f(e / 5)} vs {f(h / 5)} m/s");
            Climb tooSteep = climb(48, 5), tooSteepSprint = climb(48, 5, sprint: true);
            check("past CRAWL_MAX (48 deg) forward still slips you back down", tooSteep.gain < 0 && tooSteepSprint.gain < 0, $"{m(tooSteep.gain)}, with sprint {m(tooSteepSprint.gain)}");
        }
    }
}
