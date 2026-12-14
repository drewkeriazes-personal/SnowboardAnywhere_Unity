using System;
using System.IO;
using System.Net.Http;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Picker;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The music bundle (tools/release/music.mjs): offered once on the menu as a toast, and in Settings > Audio > Music
    /// download, installed by <see cref="MusicBundle"/> into the profile's music-bundle/ from the pinned release or from
    /// SBA_MUSIC_BUNDLE (a file path or URL; the pinned sha256 is still checked). The offer comes back at the next start
    /// until the player installs it or says Not now. When it lands the music reloads onto it.
    /// </summary>
    public sealed class MusicFlow
    {
        public const string OfferSave = "musicOffer", ToastId = "music-bundle";
        const float ToastEvery = 0.25f; // seconds between the progress toast's refreshes

        readonly MusicManifest _pin;
        readonly ISaveStore _saves;
        readonly ToastStack _toasts;
        readonly MusicPlayer _music;
        readonly HttpClient _http;
        PackJob _job;
        string _failed;
        float _toastTimer;

        /// <summary>the manifest the game expects (the play mode tests pin their own zip); null: the shipped pin</summary>
        public static MusicManifest TestPin { get; set; }
        public static string Root(string userDir) => Path.Combine(userDir, "music-bundle");
        string Source => Environment.GetEnvironmentVariable("SBA_MUSIC_BUNDLE");
        public bool Installed => MusicBundle.Installed(MusicPlayer.BundleRoot, _pin) != null;
        string Size => $"{Math.Round(_pin.Bytes / 1048576.0)} MB";

        public MusicFlow(ISaveStore saves, ToastStack toasts, SettingsScreen settings, MusicPlayer music, HttpClient http)
        {
            _pin = TestPin ?? MusicPlayer.Pin;
            _saves = saves;
            _toasts = toasts;
            _music = music;
            _http = http;
            settings.musicDownload = () => { Download(); return Status(); };
            settings.musicStatus = Status;
        }

        /// <summary>the menu's one-time offer: not installed, the player's own folder has no music, not declined or done</summary>
        public void Offer()
        {
            if (_pin == null || Installed || _saves.getItem(OfferSave) != null || Playlists.FromFolder(MusicPlayer.OwnFolder).Count > 0) return;
            _toasts.Put(new ToastModel
            {
                id = ToastId, kind = ToastKind.update, title = "Music isn't installed",
                detail = "The stations' tracks are a download of their own. Until then the built-in jukebox plays.",
                actionLabel = $"Download music ({Size})", action = Download,
                altLabel = "Not now", alt = () => _saves.setItem(OfferSave, "declined"),
            });
        }

        /// <summary>start the download, unless it runs or is done</summary>
        public void Download()
        {
            if (_pin == null || Installed || (_job != null && _job.running)) return;
            _failed = null;
            _job = MusicBundle.Download(_pin, MusicPlayer.BundleRoot, Source, _http);
            _toastTimer = ToastEvery;
        }

        public string Status()
        {
            if (_pin == null) return "No music bundle in this build";
            if (_job != null && _job.running) return _job.Line();
            if (Installed) return $"Installed (version {_pin.Version})";
            if (_failed != null) return $"Failed: {_failed}";
            return $"Not installed ({Size})";
        }

        /// <summary>once a frame: the progress toast while it runs, then the music reloads (done) or the failed toast</summary>
        public void Frame(float dt)
        {
            if (_job == null) return;
            if (_job.running)
            {
                if ((_toastTimer += dt) < ToastEvery) return;
                _toastTimer = 0;
                _toasts.Put(new ToastModel { id = ToastId, kind = ToastKind.downloading, title = "Downloading music", detail = _job.Line() });
                return;
            }
            var job = _job;
            _job = null;
            if (job.phase == "done")
            {
                _saves.setItem(OfferSave, "installed");
                _music.Reload();
                _toasts.Put(new ToastModel { id = ToastId, kind = ToastKind.ready, title = "Music installed", detail = "The stations play their tracks now." });
            }
            else if (job.phase == "error")
            {
                _failed = job.error;
                _toasts.Put(new ToastModel { id = ToastId, kind = ToastKind.failed, title = "The music download failed", detail = job.error,
                    actionLabel = "Try again", action = Download });
            }
        }
    }
}
