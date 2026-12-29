using System;
using System.Threading;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// The loaded tiles of one set, a slot per tile of its grid. A tile goes in or out with one reference write, so the
    /// workers read while the main thread loads: a read gets the whole tile or none.
    /// </summary>
    sealed class TileGrid<T> where T : class
    {
        readonly int tilesX, tilesY;
        readonly T[] tiles;
        /// <summary>the tiles <see cref="SetAside"/> took out; null until it has</summary>
        T[] aside;

        public TileGrid(GridMeta meta)
        {
            (tilesX, tilesY) = (meta.TilesX, meta.TilesY);
            tiles = new T[tilesX * tilesY];
        }

        bool Inside(int tx, int ty) => (uint)tx < (uint)tilesX && (uint)ty < (uint)tilesY;

        /// <summary>the tile, or null when it is not loaded or outside the grid</summary>
        public T Get(int tx, int ty) => Inside(tx, ty) ? tiles[ty * tilesX + tx] : null;

        /// <summary>a decoded tile in, or null to drop it</summary>
        public void Set(int tx, int ty, T data)
        {
            if (!Inside(tx, ty))
                throw new ArgumentOutOfRangeException(nameof(tx), $"tile {tx}_{ty} is outside the {tilesX} x {tilesY} grid");
            Volatile.Write(ref tiles[ty * tilesX + tx], data); // release: the samples are written before the tile can be seen
        }

        /// <summary>every tile out, as before the first was loaded, and kept decoded for <see cref="Aside"/></summary>
        public void SetAside()
        {
            aside ??= new T[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null) continue;
                aside[i] = tiles[i];
                Volatile.Write(ref tiles[i], null);
            }
        }

        /// <summary>the tile as it was when it was set aside, or null</summary>
        public T Aside(int tx, int ty) => aside != null && Inside(tx, ty) ? aside[ty * tilesX + tx] : null;

        public int Count
        {
            get
            {
                int n = 0;
                foreach (var t in tiles) if (t != null) n++;
                return n;
            }
        }
    }
}
