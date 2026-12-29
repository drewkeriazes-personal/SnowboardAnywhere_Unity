using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>the layer of an instance slot's key (layer, cell x, cell y)</summary>
    public static class InstanceLayer
    {
        public const int Tree = 0, Rock = 1, Shrub = 2;
    }

    /// <summary>an axis-aligned box in the Unity frame round a slot's instances, for the cull; the default is the zero box</summary>
    public struct InstanceBounds
    {
        public Float3 Min, Max;

        public InstanceBounds(Float3 min, Float3 max) { Min = min; Max = max; }

        /// <summary>grow to hold <paramref name="b"/> as well</summary>
        public void Encapsulate(InstanceBounds b)
        {
            Min = new Float3(UnityMath.Min(Min.X, b.Min.X), UnityMath.Min(Min.Y, b.Min.Y), UnityMath.Min(Min.Z, b.Min.Z));
            Max = new Float3(UnityMath.Max(Max.X, b.Max.X), UnityMath.Max(Max.Y, b.Max.Y), UnityMath.Max(Max.Z, b.Max.Z));
        }
    }

    /// <summary>
    /// Where instances that are not generated trees go to be drawn (TreeRenderer): a rock cell's, the gathered shrubs'.
    /// A slot put again under its key replaces the one drawn.
    /// </summary>
    public interface IInstanceSink
    {
        /// <summary>the GPU side is up: <see cref="Put"/> can take instances</summary>
        bool Ready { get; }

        /// <summary>
        /// <paramref name="instances"/> under <paramref name="key"/>; with <paramref name="ground"/> (a pack rect: min x,
        /// min y, max x, max y) they wait until the ground drawn there is real. No instances takes out what was there
        /// </summary>
        void Put((int layer, int cx, int cy) key, TreeGpu[] instances, InstanceBounds bounds, double[] ground = null);

        /// <summary>take out what is drawn or waiting under <paramref name="key"/></summary>
        void Remove((int layer, int cx, int cy) key);
    }
}
