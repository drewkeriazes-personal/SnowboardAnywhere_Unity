using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>the music bundle the game expects (StreamingAssets/music-bundle.json, written by tools/release/music.mjs --pin)</summary>
    public sealed class MusicManifest
    {
        public int Version { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Bytes { get; set; }

        /// <summary>the manifest in `file`, or null when it is missing or not readable</summary>
        public static MusicManifest Read(string file)
        {
            var o = JsonText.ReadFile(file);
            if (o == null || JsonText.Str(o, "sha256") == null) return null;
            return new MusicManifest
            {
                Version = (int)JsonText.Num(o, "version"), Url = JsonText.Str(o, "url"),
                Sha256 = JsonText.Str(o, "sha256"), Bytes = (long)JsonText.Num(o, "bytes"),
            };
        }
    }

    /// <summary>
    /// The music as its own download: the release zip of the repo's music/ folder, installed into `root/&lt;version&gt;/`
    /// (root: the user folder's music-bundle/, never the player's own music folder) through <see cref="ReleaseZip"/>, as
    /// packs are. A version folder counts only with its marker's sha256 equal to the manifest's and a playlist.json; a
    /// new install removes every other version and any leftover of a killed one.
    /// </summary>
    public static class MusicBundle
    {
        public const string MARKER = ".bundle.json";
        /// <summary>the bundle zip's one top folder</summary>
        const string TOP = "music";

        /// <summary>the installed bundle's music folder (what Playlists.FromFolder reads), or null when it is not installed</summary>
        public static string Installed(string root, MusicManifest m)
        {
            if (m == null || string.IsNullOrEmpty(root)) return null;
            string dir = Path.Combine(root, m.Version.ToString()), music = Path.Combine(dir, TOP);
            var mark = JsonText.ReadFile(Path.Combine(dir, MARKER));
            return mark != null && JsonText.Str(mark, "sha256") == m.Sha256 && File.Exists(Path.Combine(music, "playlist.json")) ? music : null;
        }

        /// <summary>
        /// download (`source`, a URL or file path, else the manifest's URL), check against the manifest's sha256 and install
        /// `m`; progress(phase, received, total); returns the music folder (at once when it is installed already)
        /// </summary>
        public static async Task<string> Install(MusicManifest m, string root, string source, HttpClient http,
            Action<Phase, long, long> progress, CancellationToken cancel)
        {
            var have = Installed(root, m);
            if (have != null) { progress(Phase.done, 0, 0); return have; }
            Directory.CreateDirectory(root);
            string v = m.Version.ToString(), dest = Path.Combine(root, v), old = Path.Combine(root, $".{v}.old");
            string zip = Path.Combine(root, ".download.zip"), incoming = Path.Combine(root, $".{v}.incoming");
            foreach (var p in new[] { incoming, old }) if (Directory.Exists(p)) Directory.Delete(p, true);
            try
            {
                await ReleaseZip.Download(string.IsNullOrEmpty(source) ? m.Url : source, m.Sha256, m.Bytes, zip, http, progress, cancel)
                    .ConfigureAwait(false);
                progress(Phase.unzip, m.Bytes, m.Bytes);
                ReleaseZip.Unzip(zip, incoming, cancel);
                if (!File.Exists(Path.Combine(incoming, TOP, "playlist.json"))) throw new InvalidDataException("the zip has no music/playlist.json");
                File.WriteAllText(Path.Combine(incoming, MARKER), JsonText.Obj(("version", JsonText.Int(m.Version)),
                    ("sha256", JsonText.Quote(m.Sha256)), ("installed", JsonText.Quote(DateTime.UtcNow.ToString("o")))));
                cancel.ThrowIfCancellationRequested();
                await ReleaseZip.SwapIn(incoming, dest, old).ConfigureAwait(false);
            }
            finally
            {
                try { File.Delete(zip); } catch (IOException) { }
                try { if (Directory.Exists(incoming)) Directory.Delete(incoming, true); } catch (IOException) { }
            }
            foreach (var d in Directory.GetDirectories(root))
                if (!string.Equals(Path.GetFileName(d), v, StringComparison.Ordinal))
                    try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            progress(Phase.done, m.Bytes, m.Bytes);
            return Path.Combine(dest, TOP);
        }

        /// <summary>start the install off the main thread; the job carries its phase, bytes and error for the UI to poll</summary>
        public static PackJob Download(MusicManifest m, string root, string source, HttpClient http)
        {
            var j = new PackJob("music");
            j.task = Task.Run(async () =>
            {
                try
                {
                    await Install(m, root, source, http, (p, r, t) =>
                    {
                        Interlocked.Exchange(ref j.received, r);
                        Interlocked.Exchange(ref j.total, t);
                        j.phase = p.ToString();
                    }, j.cancel.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (j.cancel.IsCancellationRequested) { j.phase = "cancelled"; }
                catch (Exception e) { j.error = e.Message; j.phase = "error"; }
            });
            return j;
        }
    }
}
