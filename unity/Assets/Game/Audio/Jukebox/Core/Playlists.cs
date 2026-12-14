using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SnowboardAnywhere.Game.Audio.Music
{
    /// <summary>playlist.json entry (TS TrackInfo): a bare filename or a credited track; `file` is relative to the music folder</summary>
    public sealed class TrackInfo
    {
        public string file, title, artist, license, url;
    }

    /// <summary>
    /// U-77: the playlists, as TS game/src/audio/Audio.ts defines them. The four stations each have a jukebox style,
    /// so a station with no files plays procedural music (Jukebox); playlist.json can add other playlists, heard
    /// under Shuffle all. No Spotify: its terms forbid games, and the source never leaves TS's private branch.
    /// </summary>
    public static class Playlists
    {
        /// <summary>TS PLAYLISTS: the built-in stations and their jukebox styles</summary>
        public static readonly (string name, string style)[] STATIONS =
        {
            ("Ska-punk", "ska"), ("Melodic house", "house"), ("Metal", "metal"), ("Lofi hip-hop", "hiphop"),
        };
        public const string SHUFFLE_ALL = "all";
        /// <summary>the files Unity can stream from a folder, by extension</summary>
        public static readonly string[] FORMATS = { ".ogg", ".wav", ".mp3", ".aif", ".aiff" };
        /// <summary>the folder of each station in TS's game/public/music, for a music folder with no playlist.json</summary>
        static readonly string[] STATION_FOLDERS = { "ska", "house", "metal", "hiphop" };

        /// <summary>
        /// TS parsePlaylists: `{ "playlists": { name: [entry...] } }`, or an older flat list (the first station). An
        /// entry is a filename (title: the name without its extension) or an object with a string `file` (title:
        /// its title, else the file). Empty playlists are dropped. `raw` is Pack.Json's output.
        /// </summary>
        public static List<(string name, List<TrackInfo> tracks)> Parse(object raw)
        {
            var o = new List<(string, List<TrackInfo>)>();
            if (raw is List<object> flat) { var l = List(flat); if (l.Count > 0) o.Add((STATIONS[0].name, l)); }
            else if (raw is Dictionary<string, object> d && d.TryGetValue("playlists", out var p) && p is Dictionary<string, object> lists)
                foreach (var kv in lists) { var l = List(kv.Value); if (l.Count > 0) o.Add((kv.Key, l)); }
            return o;
        }

        static List<TrackInfo> List(object v) => v is List<object> a ? a.Select(Entry).Where(t => t != null).ToList() : new List<TrackInfo>();

        static TrackInfo Entry(object e)
        {
            if (e is string s) return new TrackInfo { file = s, title = Regex.Replace(s, @"\.[a-z0-9]+$", "", RegexOptions.IgnoreCase) };
            if (!(e is Dictionary<string, object> d) || !(d.TryGetValue("file", out var f) && f is string file)) return null;
            string S(string k) => d.TryGetValue(k, out var v) ? v as string : null;
            var title = S("title");
            return new TrackInfo { file = file, title = string.IsNullOrEmpty(title) ? file : title, artist = S("artist"), license = S("license"), url = S("url") };
        }

        /// <summary>
        /// The folder the game plays: the player's own when it has music (as <see cref="FromFolder"/> reads it), else
        /// the installed music bundle (null when there is none: no playlists, so the jukebox). A player's playlist.json
        /// that does not parse counts as no music, so a broken file falls back to the bundle instead of muting it.
        /// </summary>
        public static string Pick(string own, string bundle) => FromFolder(own).Count > 0 ? own : bundle;

        /// <summary>
        /// The playlists of a music folder: its playlist.json (TS's game/public/music layout, so that folder can be
        /// copied in as it is), else one playlist per subfolder holding audio files, in name order. A subfolder named
        /// like a station or TS's folder for it (ska, house, metal, hiphop) fills that station; any other name is a
        /// playlist of its own.
        /// </summary>
        public static List<(string name, List<TrackInfo> tracks)> FromFolder(string dir)
        {
            var o = new List<(string, List<TrackInfo>)>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return o;
            var json = Path.Combine(dir, "playlist.json");
            if (File.Exists(json))
            {
                try { return Parse(Pack.Json.Parse(File.ReadAllText(json))); }
                catch (Exception) { return o; } // TS: a playlist.json that does not parse is no music
            }
            foreach (var sub in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var files = Directory.GetFiles(sub).Where(f => FORMATS.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(f => Path.GetFileName(sub) + "/" + Path.GetFileName(f)).ToList();
                if (files.Count == 0) continue;
                var name = Path.GetFileName(sub);
                for (int k = 0; k < STATIONS.Length; k++)
                    if (name.Equals(STATIONS[k].name, StringComparison.OrdinalIgnoreCase) || name.Equals(STATION_FOLDERS[k], StringComparison.OrdinalIgnoreCase)) name = STATIONS[k].name;
                o.Add((name, List(files.Cast<object>().ToList())));
            }
            return o;
        }
    }
}
