using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Serialization;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.ParkCheck
{
    /// <summary>Lays a parks block on a pack's ground with the game's code, rides its jumps, and says what builds and lands.</summary>
    public sealed class Checker
    {
        static readonly ParkSize[] AllSizes = { ParkSize.Small, ParkSize.Medium, ParkSize.Large };

        /// <summary>rounding between the length a jump was fitted to its room with and its own (m)</summary>
        const double RoomSlack = 0.01;

        /// <summary>a jump spot tried at one size: the copy of its park, and the entry there</summary>
        sealed class Trial { public Park Park; public ParkFeature Feature; }

        readonly ParkRide _ride;
        /// <summary>each jump spot's trials by size; empty when not asked for</summary>
        readonly Dictionary<ParkFeature, Dictionary<ParkSize, Trial>> _trials = new Dictionary<ParkFeature, Dictionary<ParkSize, Trial>>();
        readonly PackParks _tried;

        /// <param name="sizes">also try every size at each jump's spot</param>
        public static Report Check(PackReader pack, ParksBlock block, bool sizes, Action<string> logError)
        {
            var report = new Report { Pack = pack.Meta.Slug, Build = pack.Meta.Build, Ok = true };
            if (block == null) return report;
            var check = new Checker(pack, block, sizes, logError);
            foreach (var park in block.Parks) report.Parks.Add(check.Row(park));
            foreach (var pipe in block.Pipes) report.Pipes.Add(check.Row(pipe));
            report.Ok = report.Pipes.All(p => p.Ok) && report.Parks.All(p => p.Lines.All(l => l.Features.All(f => f.Ok)));
            return report;
        }

        Checker(PackReader pack, ParksBlock block, bool sizes, Action<string> logError)
        {
            _ride = new ParkRide(pack, new Features { Parks = block }, logError);
            var trials = new ParksBlock();
            trials.Pipes.AddRange(block.Pipes);
            if (sizes)
                foreach (var park in block.Parks)
                    foreach (var line in park.Lines)
                        foreach (var f in line.Features.Where(f => f.Type == ParkFeatureType.Jump))
                        {
                            _trials[f] = AllSizes.Where(s => s != f.Size).ToDictionary(s => s, s => Try(park, line, f, s));
                            trials.Parks.AddRange(_trials[f].Values.Select(t => t.Park));
                        }
            _tried = trials.Parks.Count > 0 ? PackParks.Lay(new Features { Parks = trials }, _ride.Ground) : null;
            _ride.Build(_ride.Parks.Jumps.Concat(_tried?.Jumps ?? Array.Empty<JumpShape>()));
        }

        /// <summary>
        /// `park` with only the features above `spot` in its line and a jump of `size` at it. The others stay as bare places: the game
        /// builds nothing there, and they still bound the jump's room.
        /// </summary>
        static Trial Try(Park park, ParkLine line, ParkFeature spot, ParkSize size)
        {
            var trial = new Trial
            {
                Park = new Park { Name = park.Name },
                Feature = new ParkFeature { Type = ParkFeatureType.Jump, Size = size, At = spot.At, X = spot.X, Y = spot.Y, Heading = spot.Heading },
            };
            foreach (var l in park.Lines)
            {
                var copy = new ParkLine { Name = l.Name };
                bool above = l == line;
                foreach (var f in l.Features)
                {
                    if (f == spot) above = false;
                    copy.Features.Add(f == spot ? trial.Feature : above ? f : new ParkFeature { X = f.X, Y = f.Y });
                }
                trial.Park.Lines.Add(copy);
            }
            return trial;
        }

        ParkRow Row(Park park) => new ParkRow
        {
            Name = park.Name,
            Lines = park.Lines.Select(l => new LineRow { Name = l.Name, Features = l.Features.Select(f => Row(park, f)).ToList() }).ToList(),
        };

        FeatureRow Row(Park park, ParkFeature f)
        {
            bool jump = f.Type == ParkFeatureType.Jump, jib = f.Type == ParkFeatureType.Rail || f.Type == ParkFeatureType.Box;
            var row = new FeatureRow { Type = f.Type, At = f.At, Offset = f.Offset, X = f.X, Y = f.Y, Heading = f.Heading };
            if (jump) row.Size = f.Size;
            if (jib) { row.Kind = f.Kind; row.Length = f.Length; }
            Fill(row, _ride.Parks, park, f);
            if (!_trials.TryGetValue(f, out var trials)) return row;
            row.Sizes = AllSizes.ToDictionary(s => s, s =>
                Fill(new Answer(), trials.TryGetValue(s, out var t) ? _tried : _ride.Parks, t?.Park ?? park, t?.Feature ?? f, f));
            row.Fits = AllSizes.Where(s => row.Sizes[s].Ok).ToList();
            return row;
        }

        /// <summary>what became of `f` in `parks`, ridden in the place of `asked` (null: it is the one built)</summary>
        Answer Fill(Answer to, PackParks parks, Park park, ParkFeature f, ParkFeature asked = null)
        {
            var built = parks.Built(f);
            to.Built = to.Ok = built != null;
            if (built is JumpShape j)
            {
                to.HillDeg = j.HillDeg;
                to.Jump = Ridden(j, PackParks.Room(park, f), asked == null ? j : _ride.Parks.Built(asked));
                // the game builds the nearest shape where none fits the room or the speed
                to.Reason = to.Jump.Length > to.Jump.Room + RoomSlack ? "noRoom"
                    : !to.Jump.Sign.Lands || !to.Jump.Pointed.Lands || !to.Jump.Timed.Lands ? "doesNotLand" : null;
                to.Ok = to.Reason == null;
            }
            else if (built is JibShape jib) to.HillDeg = jib.HillDeg;
            else Explain(to, parks.ProblemList.FirstOrDefault(p => p.Feature == f));
            return to;
        }

        static void Explain(Answer to, ParkProblem p)
        {
            to.Reason = p == null ? "unknownType" : new CamelCaseNamingStrategy().GetPropertyName(p.Reason.ToString(), false);
            to.Problem = p?.Text ?? "a feature of a type the game does not know";
            if (p != null && !double.IsNaN(p.HillDeg)) to.HillDeg = p.HillDeg;
        }

        /// <summary>`j` ridden among everything built, in the place of `instead`</summary>
        JumpRow Ridden(JumpShape j, double room, IParkFeature instead)
        {
            var all = _ride.Ground.edits;
            if (j != instead)
            {
                // its own lanes, which are the park's down to it and round it
                var edits = new TerrainEdits { Lanes = _tried.Ridden().Lanes };
                foreach (var e in all.All) if (e != instead) edits.Add(e);
                edits.Add(j);
                _ride.Ground.edits = edits;
            }
            var row = new JumpRow
            {
                Length = j.EndS, Room = room, Landing = j.LandingLength, LipHeight = j.LipHeight, SpeedMark = j.DropMark,
                Sign = Run(j, j.ClearSpeed), Pointed = Run(j, j.FlowSpeed), Timed = Run(j, j.TimedSpeed),
            };
            _ride.Ground.edits = all;
            return row;
        }

        RunRow Run(JumpShape j, double speed)
        {
            var run = _ride.AtTheLip(j, speed);
            return new RunRow { Speed = speed, Distance = run.Down - j.LipS, Lands = run.LandsClean(j), Quality = run.Quality };
        }

        PipeRow Row(ParkPipe p)
        {
            var row = new PipeRow { Name = p.Name, Park = p.Park };
            var problem = _ride.Parks.ProblemList.FirstOrDefault(q => q.Pipe == p);
            row.Built = problem == null;
            // OpenStreetMap's bare mark of a halfpipe, which the game leaves out on purpose
            row.Ok = row.Built || p.Wall == null || p.Width == null || p.Length == null;
            if (problem != null) Explain(row, problem);
            return row;
        }
    }
}
