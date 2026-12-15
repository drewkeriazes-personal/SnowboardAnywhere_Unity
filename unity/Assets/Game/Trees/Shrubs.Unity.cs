using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>The Unity half of <see cref="Shrubs"/>: the shipped species rule, the Unity log, and the band's shader global.</summary>
    public sealed partial class Shrubs
    {
        static readonly int BandId = Shader.PropertyToID("_ShrubBand");

        /// <param name="trees">draws the shrubs; null draws none (colliders only)</param>
        /// <param name="feed">takes the colliders; null makes none (a still, the menu)</param>
        public Shrubs(PackReader pack, DemGround ground, TreeRenderer trees, ColliderFeed feed)
            : this(pack, ground, trees, feed, ShippedContract.Value.Species, Debug.LogError) { }

        partial void ShowBand() => Shader.SetGlobalVector(BandId, new Vector4(-2, -1, Band.Near, Band.Far));
    }
}
