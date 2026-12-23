using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The pack's halfpipes (`parks.pipes`): each with a wall, a width and a length is built at its line's top, down its
    /// heading, with the snow round it. One missing a size is OpenStreetMap's mark of some halfpipe, which may be a mini one,
    /// and is left out.
    /// </summary>
    public sealed partial class PackParks
    {
        /// <summary>between the places a feature's ground is tested for a pipe's snow (m)</summary>
        const double PipeTestStep = 2;

        public IReadOnlyList<PipeShape> Pipes => _pipes;
        /// <summary>the ridden snow of each of <see cref="Pipes"/></summary>
        public IReadOnlyList<PipeSnow> PipeSnows => _pipeSnow;
        readonly List<PipeShape> _pipes = new List<PipeShape>();
        readonly List<PipeSnow> _pipeSnow = new List<PipeSnow>(), _pipeDrawn = new List<PipeSnow>();
        readonly List<string> _pipeText = new List<string>();

        /// <summary>everything built, as ridden</summary>
        public TerrainEdits Ridden() => Edits(_pipeSnow);

        /// <summary>everything built, as the terrain draws it; null where that is the ridden snow, with no pipe</summary>
        public TerrainEdits Drawn() => _pipes.Count > 0 ? Edits(_pipeDrawn) : null;

        TerrainEdits Edits(IEnumerable<PipeSnow> pipes)
        {
            var edits = new TerrainEdits { Lanes = _lanes };
            foreach (var e in pipes.Concat<ITerrainEdit>(_jumps).Concat(_jibs)) edits.Add(e);
            return edits;
        }

        void LayPipes(IGround ground, string knobs)
        {
            foreach (var p in _block?.Pipes ?? new List<ParkPipe>())
            {
                string where = string.IsNullOrWhiteSpace(p.Name) ? "a halfpipe" : p.Name;
                var spec = SpecOf(p);
                if (spec == null)
                {
                    _problems.Add(new ParkProblem(ParkProblemReason.PipeSize,
                        $"{where}: no line, or not all of a wall, a width and a length: not built", pipe: p));
                    continue;
                }
                try { spec = PipeSpec.Parse(knobs, spec); }
                catch (FormatException e)
                {
                    _problems.Add(new ParkProblem(ParkProblemReason.PipeKnobs, $"{where}: {e.Message}; the pack's own sizes instead", pipe: p));
                }
                var pipe = PipeLine.At(ground, p.Line[0][0], p.Line[0][1], p.Heading * Tuning.D2R, spec, out double hill);
                var snow = pipe == null ? null : new PipeSnow(pipe, (x, y) => ground.groundHeight(x, y));
                if (snow == null || !snow.Whole)
                {
                    _problems.Add(new ParkProblem(ParkProblemReason.Hill, string.Format(CultureInfo.InvariantCulture,
                        "{0}: a {1} m wall, {2} m wide and {3} m long, does not build on a {4:F1} deg hill", where, spec.Wall, spec.Width,
                        spec.Length, hill), pipe: p, hillDeg: hill));
                    continue;
                }
                _pipes.Add(pipe);
                _pipeSnow.Add(snow);
                _pipeDrawn.Add(new PipeSnow(pipe, (x, y) => ground.groundHeight(x, y), drawn: true));
                _pipeText.Add(string.Format(CultureInfo.InvariantCulture, "{0} ({1} m walls, {2} by {3} m, {4:F1} deg)", where, spec.Wall,
                    spec.Width, spec.Length, pipe.HillDeg));
            }
        }

        /// <summary>the pack's sizes for a pipe; null without all of them, or without a place</summary>
        static PipeSpec SpecOf(ParkPipe p) =>
            p.Line.Length > 0 && p.Wall is double wall && p.Width is double width && p.Length is double length
                ? PipeSpec.Sized(wall, width, length) : null;

        delegate void PointAt(double s, double t, out double x, out double y);

        /// <summary>whether a feature `length` m long and `half` m to each side would stand on a pipe's snow; reports it</summary>
        bool OnPipe(string where, ParkFeature f, string what, double length, double half, PointAt point)
        {
            foreach (var snow in _pipeSnow)
                for (double s = 0; s <= length; s += PipeTestStep)
                    for (int side = -1; side <= 1; side++)
                    {
                        point(s, side * half, out double x, out double y);
                        if (!snow.Covers(x, y)) continue;
                        _problems.Add(new ParkProblem(ParkProblemReason.OnPipe, string.Format(CultureInfo.InvariantCulture,
                            "{0}: the {1} at {2:F0} m down the run is on a pipe's snow: not built", where, what, f.At), f));
                        return true;
                    }
            return false;
        }

        /// <summary>
        /// The drop-in `at` above `f`; one in a pipe goes to the pipe's flat beside it, facing `f`. On a wall a rider down the line
        /// stands across his fall line and stays there. The flat lies on the hill (<see cref="PipeLine.At"/>), so from it he has the
        /// speed the line was built for.
        /// </summary>
        double[] OffWalls(ParkFeature f, double[] at)
        {
            foreach (var pipe in _pipes)
            {
                if (!pipe.SheetAt(at[0], at[1], out _, out _)) continue;
                pipe.Plan(at[0], at[1], out double along, out _);
                pipe.FromPlan(along, 0, out double dx, out double dy);
                double x = pipe.X + dx, y = pipe.Y + dy;
                return new[] { x, y, Math.Atan2(f.X - x, f.Y - y) };
            }
            return at;
        }

        /// <summary>the drop-in above the first pipe, as <see cref="DropIn(ParkFeature)"/>; null without one</summary>
        public double[] PipeDropIn() => _pipes.Count > 0 ? PipeTestLine.DropIn(_pipes[0]) : null;
    }
}
