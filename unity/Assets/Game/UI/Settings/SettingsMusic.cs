using System;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>Settings > Audio > Music download: the app's music bundle download and its line, kept fresh while it runs</summary>
    public sealed partial class SettingsScreen
    {
        const string MusicRow = "music-download";
        const float MusicLineEvery = 0.25f; // seconds between the status line's refreshes

        /// <summary>start the music download (or say why not); the status line after the press</summary>
        public Func<string> musicDownload;
        /// <summary>the music bundle's state: installed, the download's progress, its error, or its size</summary>
        public Func<string> musicStatus;
        float musicTimer;

        void TickMusic(float dt)
        {
            if (musicStatus == null || (musicTimer += dt) < MusicLineEvery) return;
            musicTimer = 0;
            foreach (var (r, e) in rowEls)
                if (r.id == MusicRow) e.Q<Label>(className: "status").text = musicStatus();
        }
    }
}
