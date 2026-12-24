using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>One cell of a pack's record layer (rocks/, shrubs/) while it is wanted.</summary>
    public sealed class RecordCell
    {
        public readonly int Cx, Cy;
        /// <summary>the cell's south-west corner (pack m)</summary>
        public readonly double MinX, MinY;
        /// <summary>the records (PackReader.RecordFloats floats each): null while they are read, empty for a cell with none</summary>
        public volatile float[] Records;

        public RecordCell(int cx, int cy, double minX, double minY) { Cx = cx; Cy = cy; MinX = minX; MinY = minY; }
    }

    /// <summary>
    /// The cells of one record layer the caller wants, read on <see cref="Workers"/>: the caller says which cells it wants
    /// each frame and which it has left, and reads <see cref="RecordCell.Records"/> once they are in. A cell the pack does
    /// not list is never read. A cell dropped while it is read is simply forgotten, so a later visit reads a new one and
    /// nothing is added twice.
    /// </summary>
    public sealed partial class RecordCells
    {
        /// <summary>the pack's instance grid; null when the pack has none (then there are no cells)</summary>
        public readonly InstancesMeta Grid;

        readonly PackReader _pack;
        readonly string _kind;
        readonly Action<string> _logError;
        readonly HashSet<string> _listed;
        readonly Dictionary<(int, int), RecordCell> _cells = new Dictionary<(int, int), RecordCell>();
        readonly List<(int, int)> _gone = new List<(int, int)>();

        /// <param name="kind">the layer's folder: "rocks" or "shrubs"</param>
        /// <param name="listed">the cells with a file, as "cx_cy"; null when the pack does not say (every cell is tried)</param>
        /// <param name="logError">where a cell file that fails to read is reported, on a worker thread</param>
        public RecordCells(PackReader pack, string kind, string[] listed, Action<string> logError)
        {
            _pack = pack; _kind = kind;
            _logError = logError ?? throw new ArgumentNullException(nameof(logError));
            Grid = pack.Meta.Instances;
            if (listed != null) _listed = new HashSet<string>(listed);
        }

        public IReadOnlyCollection<RecordCell> Cells => _cells.Values;

        /// <summary>the cell indices under a box (pack m), clamped to the grid</summary>
        public (int cx0, int cy0, int cx1, int cy1) Range(double minX, double minY, double maxX, double maxY)
        {
            double cs = Grid.CellSize;
            int Cell(double v, double min) => (int)Math.Floor((v - min) / cs);
            return (Math.Max(0, Cell(minX, Grid.MinX)), Math.Max(0, Cell(minY, Grid.MinY)),
                Math.Min(Grid.CellsX - 1, Cell(maxX, Grid.MinX)), Math.Min(Grid.CellsY - 1, Cell(maxY, Grid.MinY)));
        }

        /// <summary>distance from a point to cell (cx, cy) (m), 0 inside</summary>
        public double Distance(int cx, int cy, double x, double y)
        {
            double cs = Grid.CellSize;
            return SquareDistance(Grid.MinX + cx * cs, Grid.MinY + cy * cs, cs, x, y);
        }

        /// <summary>distance from a point to the square of side <paramref name="size"/> at (minX, minY) (m), 0 inside</summary>
        public static double SquareDistance(double minX, double minY, double size, double x, double y)
        {
            double dx = Math.Max(0, Math.Max(minX - x, x - minX - size)), dy = Math.Max(0, Math.Max(minY - y, y - minY - size));
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>the cell, its read started if this is the first ask since it was dropped</summary>
        public RecordCell Want(int cx, int cy)
        {
            if (_cells.TryGetValue((cx, cy), out var c)) return c;
            c = new RecordCell(cx, cy, Grid.MinX + cx * Grid.CellSize, Grid.MinY + cy * Grid.CellSize);
            _cells.Add((cx, cy), c);
            string key = $"{cx}_{cy}";
            if (_listed != null && !_listed.Contains(key)) c.Records = Array.Empty<float>();
            else
                Workers.Run(() =>
                {
                    var records = Array.Empty<float>();
                    try { records = _pack.ReadRecords(_kind, key); }
                    catch (Exception e) { _logError($"{_kind}/{key}.bin: {e.Message}"); }
                    // after the log, so a cell that reads as done has reported its error, and even when the log throws
                    finally { c.Records = records; }
                });
            return c;
        }

        /// <summary>forget every cell <paramref name="gone"/> says the caller has left, telling <paramref name="dropped"/> first</summary>
        public void Drop(Func<RecordCell, bool> gone, Action<RecordCell> dropped)
        {
            _gone.Clear();
            foreach (var kv in _cells) if (gone(kv.Value)) _gone.Add(kv.Key);
            foreach (var key in _gone) { dropped(_cells[key]); _cells.Remove(key); }
        }
    }
}
