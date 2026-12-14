using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>TS trackVertex with no traffic layer: the coherence along a run's axis and on the fall line.</summary>
    public sealed class TrackFallbackTests
    {
        [Test]
        public void FallbackCoherence()
        {
            var axis = TerrainTracks.Fallback(0.02, 0, true, true);
            Assert.AreEqual(0.9f, axis.X, 1e-6f, "a run's axis: 0.9 whatever its slope");
            Assert.AreEqual(0.55f, axis.Z, 1e-6f);
            var flat = TerrainTracks.Fallback(0, 0, false, false);
            Assert.AreEqual((0f, 0f), (flat.X, flat.Y), "flat: no direction");
            Assert.AreEqual(0.45f, flat.Z, 1e-6f, "but the density stays");
            var mid = TerrainTracks.Fallback(0, -0.09, false, false); // half way from 0.03 to 0.15: smoothstep 0.5
            Assert.AreEqual(-0.45 * 0.5, mid.Y, 1e-6, "the fall line's coherence grows with its slope");
            Assert.AreEqual(0, TerrainTracks.Fallback(0.03, 0, false, false).X, 1e-7, "none at 3 %");
        }
    }
}
