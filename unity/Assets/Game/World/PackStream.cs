using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// FEAT-429 (U-40): a pack and its tiles streaming in off the main thread; what terrain, trees and the rest subscribe to.
    /// Request asks for the tiles of a set under a rect; the PNG read and decode run on <see cref="Workers"/> (HeightSet.Decode
    /// and MaskSet.Decode are pure), and <see cref="Apply"/>, once a frame on the main thread, hands them to their sets
    /// and raises <see cref="TileLoaded"/>. A tile with no file counts as in, as the TS
    /// loader's "missing" does. Grown from the U-11 spike's TileStreamer.
    /// </summary>
    public sealed partial class PackStream
    {
        public readonly PackReader Reader;

        /// <summary>main thread, from Apply: a tile of a HeightSet or MaskSet is in (tx, ty its tile index); not raised for a missing file</summary>
        public event Action<object, int, int> TileLoaded;

        readonly ConcurrentQueue<Action> landed = new ConcurrentQueue<Action>();
        readonly HashSet<(object set, int tx, int ty)> pending = new HashSet<(object, int, int)>();
        readonly HashSet<(object set, int tx, int ty)> ready = new HashSet<(object, int, int)>();
        // a tile whose read or decode threw: never ready, never retried, so whatever waits on it waits instead of drawing flat
        readonly HashSet<(object set, int tx, int ty)> failed = new HashSet<(object, int, int)>();
        long decodeTicks;
        readonly List<TileCost> tiles = new List<TileCost>();

        readonly Action<string> _logError;

        /// <param name="logError">where a tile that fails to read or decode is reported, on a worker thread</param>
        public PackStream(PackReader reader, Action<string> logError)
        {
            Reader = reader;
            _logError = logError ?? throw new ArgumentNullException(nameof(logError));
        }

        /// <summary>
        /// <paramref name="packsOption"/> (-packs; null when not given), else the SBA_PACKS environment variable, else packs/
        /// beside the checkout that holds <paramref name="assetsDir"/> (its unity/Assets folder; read only, never inside a
        /// worktree). A player with neither gets SBA_PACKS from the packs folder beside it (PlayerPacks).
        /// </summary>
        public static string DefaultPacksDir(string packsOption, string assetsDir)
        {
            if (packsOption != null) return Path.GetFullPath(packsOption);
            string env = Environment.GetEnvironmentVariable("SBA_PACKS");
            return !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(assetsDir, "..", "..", "..", "packs"));
        }

        public int Pending => pending.Count;
        public int Loaded => ready.Count;
        public int Failed => failed.Count;
        /// <summary>summed worker time reading and decoding tiles, ms (the threads overlap, so more than wall time)</summary>
        public double DecodeMs => Ms(decodeTicks);
        /// <summary>main thread: every tile that landed with data, in order (not a missing or failed one), for the perf report</summary>
        public IReadOnlyList<TileCost> Tiles => tiles;

        /// <summary>
        /// The ground under a point now, on the calling thread: loads the tile under it in every height set that holds it
        /// (so the finest set answers, as TS Pack.groundHeight reads the finest loaded), then the DEM height. For a camera
        /// that must be placed before anything has streamed (the eye camera, a still capture).
        /// </summary>
        public double GroundNow(double x, double y)
        {
            foreach (var s in Reader.Sets)
            {
                if (!s.Contains(x, y)) continue;
                int tx = (int)Math.Floor((x - s.Meta.MinX) / s.Size), ty = (int)Math.Floor((y - s.Meta.MinY) / s.Size);
                if (!s.IsLoaded(tx, ty)) s.LoadTile(tx, ty);
            }
            return Reader.DemHeight(x, y);
        }

        /// <summary>main thread: hand the decoded tiles to their sets; the number handed over</summary>
        public int Apply()
        {
            int n = 0;
            while (landed.TryDequeue(out var a)) { a(); n++; }
            return n;
        }

        /// <summary>ask for every tile of a height set under a rect (pack metres); true when they are all in</summary>
        public bool Request(HeightSet s, double minX, double minY, double maxX, double maxY) =>
            Request(s, s.Meta, s.Size, Path.GetDirectoryName(s.TilePath(0, 0)), minX, minY, maxX, maxY,
                (b, n) => HeightSet.Decode(b, n), (tx, ty, d) => s.SetTile(tx, ty, (float[])d));

        public bool Request(MaskSet m, double minX, double minY, double maxX, double maxY, string dir) =>
            Request(m, m.Meta, m.Size, dir, minX, minY, maxX, maxY,
                (b, n) => MaskSet.Decode(b, n, m.Single), (tx, ty, d) => m.SetTile(tx, ty, (byte[])d));

        bool Request(object set, GridMeta g, double size, string dir, double minX, double minY, double maxX, double maxY,
            Func<byte[], int, object> decode, Action<int, int, object> put)
        {
            int tx0 = Math.Max(0, (int)Math.Floor((minX - g.MinX) / size)), tx1 = Math.Min(g.TilesX - 1, (int)Math.Floor((maxX - g.MinX) / size));
            int ty0 = Math.Max(0, (int)Math.Floor((minY - g.MinY) / size)), ty1 = Math.Min(g.TilesY - 1, (int)Math.Floor((maxY - g.MinY) / size));
            bool all = true;
            for (int ty = ty0; ty <= ty1; ty++)
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    var key = (set, tx, ty);
                    if (ready.Contains(key)) continue;
                    all = false;
                    if (failed.Contains(key) || !pending.Add(key)) continue;
                    string path = Path.Combine(dir, $"{tx}_{ty}.png"), name = Path.GetFileName(dir);
                    int x = tx, y = ty;
                    Workers.Run(() =>
                    {
                        long t0 = Stopwatch.GetTimestamp(), read = t0;
                        object data = null;
                        int bytes = 0;
                        bool threw = false;
                        try
                        {
                            if (File.Exists(path))
                            {
                                byte[] file = File.ReadAllBytes(path);
                                (bytes, read) = (file.Length, Stopwatch.GetTimestamp());
                                data = decode(file, g.TileSize);
                            }
                        }
                        catch (Exception e) { threw = true; _logError($"tile {path}: {e.Message}"); }
                        finally // even when the log throws, or the tile would stay pending for ever
                        {
                            long done = Stopwatch.GetTimestamp();
                            System.Threading.Interlocked.Add(ref decodeTicks, done - t0);
                            landed.Enqueue(() =>
                            {
                                pending.Remove(key);
                                if (threw) { failed.Add(key); return; }
                                if (data != null)
                                {
                                    long at = Stopwatch.GetTimestamp();
                                    put(x, y, data);
                                    TileLoaded?.Invoke(set, x, y);
                                    tiles.Add(new TileCost(name, at, bytes,
                                        Ms(read - t0), Ms(done - read), Ms(Stopwatch.GetTimestamp() - at)));
                                }
                                ready.Add(key);
                            });
                        }
                    });
                }
            return all;
        }

        static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    }
}
