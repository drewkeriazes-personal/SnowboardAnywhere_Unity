using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.Audio.Music
{
    /// <summary>what the queue plays on: a file track or a jukebox track (MusicPlayer in Unity, a recorder in the tests)</summary>
    public interface IMusicOut
    {
        void PlayFile(TrackInfo track);
        void PlayBuiltin(string style, int seed);
        /// <summary>TS music.pause() and jukebox.stop()</summary>
        void Stop();
        /// <summary>TS jukebox.playing: a jukebox track is playing (false in the breath after its last bar)</summary>
        bool builtinPlaying { get; }
    }

    /// <summary>
    /// U-77: the play queue, TS GameAudio's music half (game/src/audio/Audio.ts): the source (files, built-in jukebox,
    /// off), the playlist or Shuffle all, every queue shuffled (TS shuffles Shuffle all only), next (N), a finished
    /// queue rebuilt (reshuffled, never opening on the song just played, fresh jukebox seeds), the now-playing text,
    /// and BUG-143's fall back to the jukebox after three file tracks fail in a row. `random` is TS's Math.random: the
    /// jukebox seed at construction and the shuffle.
    /// </summary>
    public sealed class MusicQueue
    {
        public sealed class Item
        {
            public string list, style;
            public TrackInfo track;
            public int seed;
        }

        /// <summary>BUG-143: file tracks failing in a row before the music falls back to the jukebox</summary>
        public const int FILE_FAILS_MAX = 3;

        readonly IMusicOut output;
        public Func<double> random;
        List<(string name, List<TrackInfo> tracks)> lists = new List<(string, List<TrackInfo>)>();
        bool loaded;
        int seed;
        public List<Item> queue = new List<Item>();
        public int qi;
        int fileFails;
        bool filesFailed;
        string nowPlayingText;

        /// <summary>"files" plays the playlists (the jukebox for a station with none), "builtin" the jukebox, "off" nothing</summary>
        public string source = "files";
        /// <summary>a playlist name or SHUFFLE_ALL</summary>
        public string playlist = "Lofi hip-hop";
        /// <summary>TS onTrack: the now-playing text each time a track starts (the toast)</summary>
        public Action<string> onTrack;

        public MusicQueue(IMusicOut output, Func<double> random)
        {
            this.output = output;
            this.random = random;
            seed = (int)Math.Floor(random() * 1000);
        }

        /// <summary>TS loadPlaylist: the playlists are in, so the music starts</summary>
        public void Load(List<(string name, List<TrackInfo> tracks)> playlists)
        {
            lists = playlists;
            loaded = true;
            StartMusic();
        }

        /// <summary>the four stations plus any other playlist the folder defines</summary>
        public List<string> playlistNames => Playlists.STATIONS.Select(s => s.name)
            .Concat(lists.Select(l => l.name).Where(n => !Playlists.STATIONS.Any(s => s.name == n))).ToList();

        static string StyleOf(string list) { foreach (var s in Playlists.STATIONS) if (s.name == list) return s.style; return "ska"; }

        List<TrackInfo> Tracks(string list) { foreach (var l in lists) if (l.name == list) return l.tracks; return null; }

        void BuildQueue()
        {
            bool files = source == "files" && !filesFailed;
            var all = playlistNames;
            var names = playlist == Playlists.SHUFFLE_ALL ? all : new List<string> { all.Contains(playlist) ? playlist : Playlists.STATIONS[0].name };
            var q = new List<Item>();
            foreach (var list in names)
            {
                var tracks = files ? Tracks(list) : null;
                if (tracks != null && tracks.Count > 0) q.AddRange(tracks.Select(t => new Item { list = list, track = t }));
                else if (Playlists.STATIONS.Any(s => s.name == list))
                    for (int k = 0; k < (names.Count > 1 ? 3 : 6); k++) q.Add(new Item { list = list, style = StyleOf(list), seed = seed++ });
            }
            // every playlist plays shuffled, so a start never opens on the same song; a
            // finished queue is rebuilt here, so each lap draws a new order
            for (int i = q.Count - 1; i > 0; i--) { int j = (int)Math.Floor(random() * (i + 1)); (q[i], q[j]) = (q[j], q[i]); }
            // a lap (qi past the end, from Advance) never opens on the song that closed the last one
            var last = qi >= queue.Count && queue.Count > 0 ? queue[queue.Count - 1].track : null;
            if (last != null && q.Count > 1 && q[0].track?.file == last.file) (q[0], q[q.Count - 1]) = (q[q.Count - 1], q[0]);
            queue = q;
            qi = 0;
        }

        /// <summary>(Re)start the music for the current source and playlist</summary>
        public void StartMusic()
        {
            if (!loaded) return;
            output.Stop();
            if (source == "off") return;
            // a fresh start (a new source or playlist, the playlists loading) tries the files again
            filesFailed = false; fileFails = 0;
            BuildQueue();
            PlayItem();
        }

        public void SetSource(string src) { if (src != source) { source = src; StartMusic(); } }
        public void SetPlaylist(string name) { if (name != playlist) { playlist = name; StartMusic(); } }

        /// <summary>every file track with its playlist, for the credits</summary>
        public IEnumerable<(string list, TrackInfo track)> credits => lists.SelectMany(l => l.tracks.Select(t => (l.name, t)));

        void PlayItem()
        {
            if (qi >= queue.Count) return;
            var it = queue[qi];
            if (it.track != null)
            {
                output.PlayFile(it.track);
                Announce($"{(!string.IsNullOrEmpty(it.track.artist) ? $"{it.track.title} by {it.track.artist}" : it.track.title)} · {it.list}");
            }
            else
            {
                output.PlayBuiltin(it.style, it.seed);
                Announce($"{Jukebox.TrackName(it.style, it.seed)} (built-in) · {it.list}");
            }
        }

        /// <summary>BUG-143: the file track playing could not load or stream: skip it; after FILE_FAILS_MAX in a row play the jukebox</summary>
        public void TrackFailed()
        {
            if (source == "off" || qi >= queue.Count || queue[qi].track == null) return;
            if (++fileFails >= FILE_FAILS_MAX)
            {
                filesFailed = true; fileFails = 0;
                output.Stop();
                BuildQueue();
                PlayItem();
            }
            else Advance();
        }

        /// <summary>a file track played (TS's 'playing' event): the failures in a row start over</summary>
        public void TrackPlaying() => fileFails = 0;

        void Announce(string text) { nowPlayingText = text; onTrack?.Invoke(text); }

        /// <summary>the toast text for the track playing ("title by artist · playlist"), null when music is off or silent</summary>
        public string nowPlaying => trackName == null ? null : nowPlayingText;

        /// <summary>the track ended (a file's end, the jukebox's breath after its last bar): the next one</summary>
        public void Advance()
        {
            if (source == "off") return;
            if (++qi >= queue.Count) BuildQueue();
            PlayItem();
        }

        /// <summary>N: the next track</summary>
        public void NextTrack() { output.Stop(); Advance(); }

        public string trackName
        {
            get
            {
                if (qi >= queue.Count || source == "off") return null;
                var it = queue[qi];
                return it.track != null ? it.track.title : output.builtinPlaying ? Jukebox.TrackName(it.style, it.seed) : null;
            }
        }
    }
}
