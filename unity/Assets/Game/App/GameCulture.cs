using System.Globalization;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The game writes and reads numbers the same on every PC: a decimal point, as TS's toFixed and JSON always do. Left to
    /// the OS culture, a German or French PC shows "1,5x" on the map and reads a saved "1.5" as 15, or throws.
    /// </summary>
    public static class GameCulture
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Apply()
        {
            var inv = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = inv; // threads made later
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = inv;
        }
    }
}
