using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Spike.Terrain
{
    /// <summary>
    /// FEAT-403 (U-11 spike): loads pack height and mask tiles off the main thread. The PNG read and decode run on the
    /// thread pool (HeightSet.Decode and MaskSet.Decode are pure); SetTile, which is not thread-safe, runs in Apply on the
    /// main thread. A tile with no file counts as in, as the TS loader's "missing" does.
    /// </summary>
    public sealed class TileStreamer
    {
        readonly ConcurrentQueue<Action> landed = new ConcurrentQueue<Action>();
        readonly HashSet<(object set, int tx, int ty)> pending = new HashSet<(object, int, int)>();
        readonly HashSet<(object set, int tx, int ty)> ready = new HashSet<(object, int, int)>();
        // a tile whose read or decode threw: never ready, never retried, so its chunk waits instead of building flat
        readonly HashSet<(object set, int tx, int ty)> failed = new HashSet<(object, int, int)>();
        long decodeTicks;

        public int Pending => pending.Count;
        public int Loaded => ready.Count;
        public int Failed => failed.Count;
        /// <summary>summed worker time reading and decoding tiles, ms (the threads overlap, so more than wall time)</summary>
        public double DecodeMs => decodeTicks * 1000.0 / Stopwatch.Frequency;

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
                    string path = Path.Combine(dir, $"{tx}_{ty}.png");
                    int x = tx, y = ty;
                    Task.Run(() =>
                    {
                        long t0 = Stopwatch.GetTimestamp();
                        object data = null;
                        bool threw = false;
                        try { if (File.Exists(path)) data = decode(File.ReadAllBytes(path), g.TileSize); }
                        catch (Exception e) { threw = true; UnityEngine.Debug.LogError($"tile {path}: {e.Message}"); }
                        System.Threading.Interlocked.Add(ref decodeTicks, Stopwatch.GetTimestamp() - t0);
                        landed.Enqueue(() =>
                        {
                            pending.Remove(key);
                            if (threw) { failed.Add(key); return; }
                            if (data != null) put(x, y, data);
                            ready.Add(key);
                        });
                    });
                }
            return all;
        }
    }
}
