namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>What the music bundle's offer and download need from the music that plays (the game's MusicPlayer).</summary>
    public interface IMusicHost
    {
        /// <summary>the bundle this build expects, or null when it ships none</summary>
        MusicManifest Pin { get; }

        /// <summary>the folder the bundle installs into (the profile's music-bundle/)</summary>
        string BundleRoot { get; }

        /// <summary>how many playlists the player's own music folder holds; any at all and the bundle is not offered</summary>
        int OwnPlaylists { get; }

        /// <summary>the bundle just installed: pick the folder again and play its playlists</summary>
        void Reload();
    }
}
