using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>Past the last jump and at the end of any line: on to a run, or to a stop at a place of his own.</summary>
    public sealed partial class ParkRidersTests
    {
        [Test]
        public void WithNowhereToGoOnToTheySlowDownAndStopApart()
        {
            var crowd = On();
            double end = _jumps[_jumps.Count - 1].Y + _jumps[_jumps.Count - 1].EndS;
            var was = new Dictionary<int, double>();
            int stood = 0;
            Run(crowd, Watcher(), 300, 60, t =>
            {
                var stand = crowd.Riders.Where(g => g.State == CrowdState.Stand).ToList();
                stood += stand.Count;
                for (int i = 0; i < stand.Count; i++)
                {
                    Assert.That(stand[i].Y, Is.GreaterThan(end), "clear of the landing");
                    for (int k = 0; k < i; k++)
                        Assert.That(Geom2D.Length(stand[i].X - stand[k].X, stand[i].Y - stand[k].Y), Is.GreaterThan(1), $"{t:F1} s");
                }
                foreach (var g in crowd.Riders)
                {
                    double v = Geom2D.Length(g.Vx, g.Vy);
                    if (g.Park == null && was.TryGetValue(g.Id, out double before))
                        Assert.That(before - v, Is.LessThan(3), $"{g.State} at {g.Y:F0}, {t:F1} s");
                    was[g.Id] = v;
                }
            });
            Assert.That(stood, Is.GreaterThan(0));
        }

        [Test]
        public void ARunBesideTheLastLandingTakesThemOn()
        {
            var crowd = On(7, 30);
            var ids = new HashSet<int>();
            int on = 0;
            Run(crowd, Watcher(), 240, 30, _ =>
            {
                foreach (var g in crowd.Riders)
                    if (g.Park != null) ids.Add(g.Id);
                    else if (g.Line.Run >= 0 && g.Y > _jumps[1].Y && ids.Remove(g.Id)) on++;
            });
            Assert.That(on, Is.GreaterThan(5));
        }

        /// <summary>more riders at once than the first places hold: they stop further up, not in each other nor over the end</summary>
        [Test]
        public void ACrowdAtAnEndAboveAJumpStopsApartAndClearOfIt()
        {
            var crowd = AtTheEnd(out var line, out var player);
            for (int i = 0; i < 60; i++) // two abreast, so they are all there together
                Put(crowd, line, 120 + 3.5 * (i / 2), 5).X += i % 2 == 0 ? 1.5 : -1.5;
            int most = 0;
            Run(crowd, player, 90, 30, t =>
            {
                var stand = crowd.Riders.Where(g => g.State == CrowdState.Stand).ToList();
                most = Math.Max(most, stand.Count);
                for (int i = 0; i < stand.Count; i++)
                {
                    Assert.That(_parks.Quiet(stand[i].X, stand[i].Y), Is.True, $"({stand[i].X:F1}, {stand[i].Y:F1}), {t:F1} s");
                    Assert.That(Geom2D.Length(stand[i].X - stand[i].StopX, stand[i].Y - stand[i].StopY), Is.LessThan(1), "at his place");
                    for (int k = 0; k < i; k++)
                        Assert.That(Geom2D.Length(stand[i].X - stand[k].X, stand[i].Y - stand[k].Y), Is.GreaterThan(0.8), $"{t:F1} s");
                }
            });
            Assert.That(most, Is.GreaterThan(40));
        }

        /// <summary>past the places at the end when he looks for one: he takes one ahead, not one he has left behind</summary>
        [Test]
        public void HeNeverTurnsBackForAPlaceBehindHim()
        {
            var crowd = AtTheEnd(out var line, out var player);
            Put(crowd, line, 200, 5);
            Run(crowd, player, 30); // the first one there finds out where its places are
            var g = Put(crowd, line, line.Ends - 0.5, 2);
            Run(crowd, player, 20, 30, t =>
            {
                double ahead = (g.StopX - g.X) * g.Hx + (g.StopY - g.Y) * g.Hy;
                if (g.State != CrowdState.Stand && g.Stopping && !g.NoPlace) Assert.That(ahead, Is.GreaterThan(-1), $"{t:F1} s");
            });
            Assert.That(g.State, Is.EqualTo(CrowdState.Stand));
        }

        /// <summary>a crowd on the run that ends above the jump, with nobody on it yet and the player well to the side</summary>
        Crowd AtTheEnd(out CrowdLine line, out Rider player)
        {
            var crowd = new Crowd(EndsAbove(), _plane, null, 7, _parks) { Enabled = true };
            player = PlayerAt(60, _jumps[0].Y - 5);
            crowd.Step(1 / 30.0, player, 0, 1, true);
            ((List<CrowdRider>)crowd.Riders).RemoveAll(g => g.Park == null);
            line = crowd.Lines.Lines[0];
            return crowd;
        }

        CrowdRider Put(Crowd crowd, CrowdLine line, double s, double speed)
        {
            line.At(s, out double x, out double y, out double tx, out double ty);
            var g = new CrowdRider
            {
                Id = 1000 + crowd.Riders.Count, Line = line, S = s, X = x, Y = y, Z = _plane.groundHeight(x, y), Hx = tx, Hy = ty,
                Speed = speed, Cruise = speed, Skill = 0.5, LeanMax = 0.6, Grip = Crowd.G * Math.Tan(0.6), Wave = 60,
            };
            ((List<CrowdRider>)crowd.Riders).Add(g);
            return g;
        }

        /// <summary>a run that comes down to 5 m above the first jump and ends there</summary>
        Features EndsAbove()
        {
            double end = _jumps[0].Y - 5;
            var features = new Features();
            features.Runs.Add(new RunFeature
            {
                Name = "Above", Difficulty = "easy",
                Points = Enumerable.Range(0, 21).Select(i => end - 300 + 15.0 * i).Select(y => new[] { 0, y, _plane.groundHeight(0, y) })
                    .ToArray(),
            });
            return features;
        }
    }
}
