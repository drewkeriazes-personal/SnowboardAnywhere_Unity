using System;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>
    /// what the local is up to in the gear room: a beer with the yeti, work on the game at his desk, a game on the floor with a
    /// friend, or a board on the bench, its base waxed or its binding screwed down
    /// </summary>
    public enum LocalScene { Cheers, Desk, Game, Wax, Bolts }

    /// <summary>
    /// Which of them a visit finds: half the time the game with his friend, else one of the rest, never the one it was the last
    /// time it was not the game.
    /// </summary>
    public sealed class LocalScenes
    {
        static readonly LocalScene[][] Places = { new[] { LocalScene.Cheers }, new[] { LocalScene.Desk },
            new[] { LocalScene.Wax, LocalScene.Bolts } };
        readonly System.Random _random;
        int _last = -1;

        public LocalScenes(int seed) => _random = new System.Random(seed);

        /// <summary>the scene -gearScene asks for, or null for any</summary>
        public static LocalScene? Named(string word) => word switch
        {
            "cheers" => LocalScene.Cheers,
            "computer" => LocalScene.Desk,
            "game" => LocalScene.Game,
            "wax" => LocalScene.Wax,
            "bolts" => LocalScene.Bolts,
            _ => (LocalScene?)null,
        };

        public LocalScene Next()
        {
            if (_random.Next(2) == 0) return LocalScene.Game;
            int n = Places.Length;
            _last = _last < 0 ? _random.Next(n) : (_last + 1 + _random.Next(n - 1)) % n;
            var jobs = Places[_last];
            return jobs[_random.Next(jobs.Length)];
        }
    }
}
