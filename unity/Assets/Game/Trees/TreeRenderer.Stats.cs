namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>The forest's draw counts and buffer sizes, read back for the measures and tests (stats only)</summary>
    public sealed partial class TreeRenderer
    {
        /// <summary>
        /// instances per LOD after the last Draw (a GPU readback; stats only): LOD0 (its one-quad cards too), LOD1, LOD2, impostors
        /// </summary>
        public long[] DrawnPerLod()
        {
            var a = ReadArgs();
            var n = new long[4];
            for (int d = 0; d < TreeDraws; d++) if (!IsShadow(d)) n[DrawLod(d)] += a[d * 5 + 1];
            return n;
        }

        /// <summary>LOD0 trees drawn as one-quad cards past the mid edge after the last Draw (a GPU readback; stats only)</summary>
        public long DrawnMid()
        {
            var a = ReadArgs();
            long n = 0;
            for (int d = MidDraws; d < TreeDraws; d++) n += a[d * 5 + 1];
            return n;
        }

        /// <summary>rocks and shrubs drawn after the last Draw, main and shadow caster draws (a GPU readback; stats only)</summary>
        public (long main, long shadow) DrawnExtras()
        {
            var a = ReadArgs();
            long main = 0, shadow = 0;
            for (int d = TreeDraws; d < Draws; d++) { if (IsShadow(d)) shadow += a[d * 5 + 1]; else main += a[d * 5 + 1]; }
            return (main, shadow);
        }

        /// <summary>every draw's IndirectDrawIndexedArgs, 5 uints a draw: the instance count at d * 5 + 1</summary>
        uint[] ReadArgs()
        {
            var a = new uint[Draws * 5];
            args.GetData(a);
            return a;
        }

        public long LiveTrees => LiveIn(TreeLayer).count;
        public int LiveCells => LiveIn(TreeLayer).slots;

        /// <summary>the instances drawn from a layer, and the slots (cells) they came in</summary>
        public (long count, int slots) LiveIn(int layer)
        {
            long n = 0; int slots = 0;
            foreach (var s in live.Values) if (s.Key.Item1 == layer) { n += s.Count; slots++; }
            return (n, slots);
        }
        /// <summary>bytes of the instance, visible-index, bucket and argument buffers</summary>
        public long BufferBytes => trees == null ? 0 : (long)trees.count * trees.stride + (long)visible.count * visible.stride + args.count * args.stride + buckets.count * buckets.stride;
    }
}
