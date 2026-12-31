using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;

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
        /// its title, else the file). Empty playlists are dropped.
        /// </summary>
        public static List<(string name, List<TrackInfo> tracks)> Parse(JToken raw)
        {
            var o = new List<(string, List<TrackInfo>)>();
            if (raw is JArray) Add(STATIONS[0].name, raw);
            else if ((raw as JObject)?["playlists"] is JObject lists)
                foreach (var list in lists) Add(list.Key, list.Value);
            return o;

            void Add(string name, JToken list)
            {
                var tracks = (list as JArray ?? new JArray()).Select(Entry).Where(t => t != null).ToList();
                if (tracks.Count > 0) o.Add((name, tracks));
            }
        }

        static TrackInfo Entry(JToken entry)
        {
            if (GameJson.Str(entry) is string file) return Track(file);
            if (!(entry is JObject saved) || GameJson.Str(saved["file"]) == null) return null;
            var t = GameJson.To<TrackInfo>(saved);
            if (string.IsNullOrEmpty(t.title)) t.title = t.file;
            return t;
        }

        static TrackInfo Track(string file) =>
            new TrackInfo { file = file, title = Regex.Replace(file, @"\.[a-z0-9]+$", "", RegexOptions.IgnoreCase) };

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
                try { return Parse(GameJson.Parse(File.ReadAllText(json))); }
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
                o.Add((name, files.ConvertAll(Track)));
            }
            return o;
        }
    }
}
