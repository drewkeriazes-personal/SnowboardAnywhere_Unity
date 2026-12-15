using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The GPU side of <see cref="TreePages{TInstance, TBounds}"/>: the one instance buffer, in pages of
    /// <see cref="TreePages{TInstance, TBounds}.Page"/> instances.
    /// </summary>
    public interface ITreeInstanceBuffer<TInstance>
    {
        /// <summary>a buffer of <paramref name="newPages"/> pages, the <paramref name="oldPages"/> already up copied across</summary>
        void Grow(int oldPages, int newPages);

        /// <summary>
        /// <paramref name="count"/> instances of <paramref name="data"/> from index <paramref name="from"/> to buffer index
        /// <paramref name="to"/>
        /// </summary>
        void Write(TInstance[] data, int from, int to, int count);
    }

    /// <summary>
    /// Which pages of the instance buffer each tree, rock or shrub slot holds, the slots waiting for the upload budget or
    /// for the ground under them, and the slots drawn. A slot's key is (layer, cell x, cell y); a slot put again under its
    /// key replaces the drawn one once it is up, so the old one draws until then.
    /// </summary>
    public sealed class TreePages<TInstance, TBounds>
    {
        public const int Page = 1024;

        public sealed class Slot
        {
            public (int, int, int) Key { get; }
            public TBounds Bounds { get; }
            public int Count { get; }
            /// <summary>the buffer pages it holds, one per <see cref="Page"/> instances; null once freed</summary>
            public int[] Pages { get; internal set; }
            internal TInstance[] Data;
            internal int Uploaded;
            /// <summary>the pack rect (min x, min y, max x, max y) whose ground it waits for; null: it does not wait</summary>
            internal readonly double[] Ground;

            internal Slot((int, int, int) key, TInstance[] data, TBounds bounds, double[] ground)
            {
                Key = key; Data = data; Count = data.Length; Bounds = bounds; Ground = ground;
            }

            /// <summary>buffer index and instance count of page i, for the cull</summary>
            public (int start, int count) Span(int i) => (Pages[i] * Page, Math.Min(Page, Count - i * Page));
        }

        readonly ITreeInstanceBuffer<TInstance> buffer;
        readonly Stack<int> free = new Stack<int>();
        readonly Dictionary<(int, int, int), Slot> live = new Dictionary<(int, int, int), Slot>();
        readonly List<Slot> queue = new List<Slot>();
        readonly List<Slot> held = new List<Slot>();
        /// <summary>the keys whose ground was once ready (TS cell.grounded): they wait no more until removed</summary>
        readonly HashSet<(int, int, int)> grounded = new HashSet<(int, int, int)>();

        public TreePages(ITreeInstanceBuffer<TInstance> buffer) => this.buffer = buffer;

        /// <summary>
        /// is the ground real over (minX, minY, maxX, maxY) pack metres (TerrainLod.GroundReady)? A slot is not uploaded
        /// until it is; null: nothing waits.
        /// </summary>
        public Func<double, double, double, double, bool> GroundReady;

        /// <summary>pages in the buffer</summary>
        public int Capacity { get; private set; }
        /// <summary>slots waiting for the ground under them</summary>
        public int Held => held.Count;
        /// <summary>slots with their pages, waiting for the upload budget</summary>
        public int Queued => queue.Count;
        public IReadOnlyCollection<Slot> Live => live.Values;

        /// <summary>a staged slot takes its pages and waits for the upload budget, or for the ground under it</summary>
        public void Enqueue((int, int, int) key, TInstance[] data, TBounds bounds, double[] ground) =>
            Enqueue(new Slot(key, data, bounds, ground));

        void Enqueue(Slot s)
        {
            if (s.Ground != null && GroundReady != null && !grounded.Contains(s.Key))
            {
                if (!GroundReady(s.Ground[0], s.Ground[1], s.Ground[2], s.Ground[3])) { held.Add(s); return; }
                grounded.Add(s.Key);
            }
            s.Pages = new int[(s.Count + Page - 1) / Page];
            for (int i = 0; i < s.Pages.Length; i++) s.Pages[i] = Alloc();
            queue.Add(s);
        }

        /// <summary>a slot waiting under key gives its pages back; the drawn one stays</summary>
        public void Unqueue((int, int, int) key)
        {
            queue.RemoveAll(s => { if (!s.Key.Equals(key)) return false; FreePages(s); return true; });
            held.RemoveAll(s => s.Key.Equals(key));
        }

        /// <summary>replace what waits under key; no instances takes the key out, and it stays grounded</summary>
        public void Put((int, int, int) key, TInstance[] data, TBounds bounds, double[] ground)
        {
            Unqueue(key);
            if (data.Length == 0) { Take(key); return; }
            Enqueue(key, data, bounds, ground);
        }

        /// <summary>take out what is drawn or waiting under key; the cell left, so its ground is asked about again</summary>
        public void Remove((int, int, int) key)
        {
            Take(key);
            grounded.Remove(key);
        }

        void Take((int, int, int) key)
        {
            Unqueue(key);
            if (live.TryGetValue(key, out var old)) { FreePages(old); live.Remove(key); }
        }

        /// <summary>ask again about the ground under every held slot; it is held again if still not ready</summary>
        public void RetryHeld()
        {
            for (int i = held.Count - 1; i >= 0; i--)
            {
                var s = held[i];
                held.RemoveAt(i);
                Enqueue(s);
            }
        }

        void FreePages(Slot s)
        {
            if (s.Pages != null) foreach (int p in s.Pages) free.Push(p);
            s.Pages = null;
        }

        int Alloc()
        {
            if (free.Count == 0) Grow(Math.Max(1024, Capacity + Capacity / 2));
            return free.Pop();
        }

        /// <summary>a buffer of <paramref name="pages"/> pages; the new ones are handed out lowest first</summary>
        public void Grow(int pages)
        {
            buffer.Grow(Capacity, pages);
            for (int p = pages - 1; p >= Capacity; p--) free.Push(p);
            Capacity = pages;
        }

        /// <summary>
        /// upload the queue in order, whole pages, until <paramref name="budget"/> instances went up (0 or less: all of it);
        /// a slot fully up replaces the one drawn under its key
        /// </summary>
        public void Upload(int budget)
        {
            if (budget <= 0) budget = int.MaxValue;
            while (queue.Count > 0 && budget > 0)
            {
                var s = queue[0];
                while (s.Uploaded < s.Pages.Length && budget > 0)
                {
                    int i = s.Uploaded++, n = Math.Min(Page, s.Count - i * Page);
                    buffer.Write(s.Data, i * Page, s.Pages[i] * Page, n);
                    budget -= n;
                }
                if (s.Uploaded < s.Pages.Length) break;
                queue.RemoveAt(0);
                if (live.TryGetValue(s.Key, out var old)) FreePages(old);
                s.Data = null;
                live[s.Key] = s;
            }
        }

        /// <summary>the instances drawn from a layer, and the slots (cells) they came in</summary>
        public (long count, int slots) LiveIn(int layer)
        {
            long n = 0; int slots = 0;
            foreach (var s in live.Values) if (s.Key.Item1 == layer) { n += s.Count; slots++; }
            return (n, slots);
        }

        /// <summary>forget every slot and page; the next slot grows a new buffer</summary>
        public void Clear()
        {
            Capacity = 0; free.Clear(); live.Clear(); queue.Clear(); held.Clear(); grounded.Clear();
        }
    }
}
