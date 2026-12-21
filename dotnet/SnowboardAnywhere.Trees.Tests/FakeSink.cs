using System.Collections.Generic;
using SnowboardAnywhere.Game.Trees;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>The renderer's side as the rocks and shrubs see it: every call in order, each put, and each removed key.</summary>
    sealed class FakeSink : IInstanceSink
    {
        public bool Ready { get; set; } = true;
        /// <summary>"Put" or "Remove", in call order</summary>
        public readonly List<string> Calls = new List<string>();
        public readonly List<((int, int, int) Key, TreeGpu[] Instances, InstanceBounds Bounds, double[] Ground)> Puts =
            new List<((int, int, int), TreeGpu[], InstanceBounds, double[])>();
        public readonly List<(int, int, int)> Removes = new List<(int, int, int)>();

        /// <summary>the last put's arguments</summary>
        public (int, int, int) Key => Puts[Puts.Count - 1].Key;
        public TreeGpu[] Instances => Puts[Puts.Count - 1].Instances;
        public InstanceBounds Bounds => Puts[Puts.Count - 1].Bounds;
        public double[] Ground => Puts[Puts.Count - 1].Ground;

        public void Put((int layer, int cx, int cy) key, TreeGpu[] instances, InstanceBounds bounds, double[] ground = null)
        {
            Calls.Add("Put"); Puts.Add((key, instances, bounds, ground));
        }

        public void Remove((int layer, int cx, int cy) key)
        {
            Calls.Add("Remove"); Removes.Add(key);
        }
    }
}
