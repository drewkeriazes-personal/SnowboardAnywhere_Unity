using System;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>what the local is up to in the gear room: a beer with the yeti, work at his desk, or a board on the bench</summary>
    public enum LocalScene { Cheers, Desk, Tune }

    /// <summary>Which of them a visit finds: any, but never the one before it again.</summary>
    public sealed class LocalScenes
    {
        readonly Random _random;
        LocalScene? _last;

        public LocalScenes(int seed) => _random = new Random(seed);

        public LocalScene Next()
        {
            int n = Enum.GetValues(typeof(LocalScene)).Length;
            int pick = _last is LocalScene last ? ((int)last + 1 + _random.Next(n - 1)) % n : _random.Next(n);
            return (_last = (LocalScene)pick).Value;
        }

        /// <summary>a scene by its word on the command line (cheers, computer, tune), or null</summary>
        public static LocalScene? Named(string word) => word switch
        {
            "cheers" => LocalScene.Cheers, "computer" => LocalScene.Desk, "tune" => LocalScene.Tune, _ => (LocalScene?)null,
        };
    }
}
