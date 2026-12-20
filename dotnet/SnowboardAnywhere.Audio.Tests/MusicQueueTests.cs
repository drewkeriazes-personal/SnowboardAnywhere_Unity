using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Music;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// Every playlist plays shuffled (beyond TS, which shuffles Shuffle all only): what the TS-recorded scenarios in
    /// <see cref="JukeboxParityTests"/> can't show over a few steps.
    /// </summary>
    public class MusicQueueTests
    {
        sealed class Out : IMusicOut
        {
            public readonly List<string> played = new List<string>();
            public bool builtinPlaying => false;
            public void PlayFile(TrackInfo t) => played.Add(t.file);
            public void PlayBuiltin(string style, int seed) => played.Add($"{style}:{seed}");
            public void Stop() { }
        }

        static MusicQueue Queue(Out o, int seed, int tracks)
        {
            var list = Enumerable.Range(0, tracks).Select(i => new TrackInfo { file = $"t{i}.ogg", title = $"T{i}" }).ToList();
            var q = new MusicQueue(o, new Rng(seed).next) { playlist = "Ska-punk" };
            q.Load(new List<(string, List<TrackInfo>)> { ("Ska-punk", list) });
            return q;
        }

        [Test]
        public void ANamedPlaylistStartsOnADifferentSong()
        {
            var firsts = new HashSet<string>();
            for (int seed = 1; seed <= 40; seed++)
            {
                var o = new Out();
                Queue(o, seed, 12);
                firsts.Add(o.played[0]);
            }
            Assert.That(firsts.Count, Is.GreaterThan(6), "40 starts open on many songs, not always the first");
        }

        [Test]
        public void EachLapReshufflesAndNeverRepeatsAtTheSeam()
        {
            foreach (int tracks in new[] { 2, 3, 12 })
            {
                var o = new Out();
                var q = Queue(o, 7, tracks);
                var laps = new HashSet<string>();
                for (int lap = 0; lap < 200; lap++)
                {
                    laps.Add(string.Join(",", q.queue.Select(it => it.track.file)));
                    for (int k = 0; k < tracks; k++) q.Advance();
                }
                for (int i = 1; i < o.played.Count; i++)
                    Assert.That(o.played[i], Is.Not.EqualTo(o.played[i - 1]), $"{tracks} tracks: play {i} repeats the song before it");
                // two songs and no repeat at the seam leave one order; more draw new ones
                Assert.That(laps.Count, tracks > 2 ? Is.GreaterThan(1) : Is.EqualTo(1), $"{tracks} tracks: the laps draw new orders");
                for (int lap = 0; lap < 200; lap++)
                    Assert.That(o.played.Skip(lap * tracks).Take(tracks).Distinct().Count(), Is.EqualTo(tracks),
                        $"{tracks} tracks: lap {lap} plays every song once");
            }
        }
    }
}
