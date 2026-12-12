namespace SnowboardAnywhere.Sim
{
    /// <summary>The mogul field as <see cref="BumpAbsorb"/> reads it (pack metres).</summary>
    public interface IBumpGround
    {
        /// <summary>the mogul amplitude here (m), after the day's mogul scale; 0 off the fields</summary>
        double MogulAmp(double x, double y);
        /// <summary>the exact bump height the physics rides (m)</summary>
        double BumpAt(double x, double y);
        /// <summary>the snow with its bumps and no bridge decks (m)</summary>
        double TerrainHeight(double x, double y);
        /// <summary>the bump as the terrain mesh draws it minus the exact one (m)</summary>
        double BumpError(double x, double y);
    }
}
