using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>Unity's window for Settings > Graphics > Display</summary>
    sealed class UnityWindow : IGameWindow
    {
        public DisplayState Now => new DisplayState(Mode, (Screen.width, Screen.height));

        static WindowMode Mode => Screen.fullScreenMode switch
        {
            FullScreenMode.ExclusiveFullScreen => WindowMode.Full,
            FullScreenMode.FullScreenWindow => WindowMode.Borderless,
            _ => WindowMode.Windowed,
        };

        /// <summary>the monitor the window is on; the first one while full screen, which may have that monitor at another size</summary>
        public (int wide, int high) Desktop
        {
            get
            {
                if (Mode == WindowMode.Full) return (Display.main.systemWidth, Display.main.systemHeight);
                var on = Screen.mainWindowDisplayInfo;
                return (on.width, on.height);
            }
        }

        public IEnumerable<(int wide, int high)> Sizes => Screen.resolutions.Select(r => (r.width, r.height));

        public bool CanTakeOver => Application.platform == RuntimePlatform.WindowsPlayer;

        public void Set(DisplayState s) => Screen.SetResolution(s.Wide, s.High,
            s.Mode == WindowMode.Full ? FullScreenMode.ExclusiveFullScreen
            : s.Mode == WindowMode.Borderless ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);

        /// <summary>
        /// The player's display, on this PC's saved choice. A run that is not the player's (a still, a measured run, a test, the
        /// Editor) and one given its size by Unity's own options (-screen-width) keep the window they started with, and save none.
        /// </summary>
        public static GameDisplay Open(ISaveStore saves, bool players)
        {
            bool own = players && !Application.isEditor && !Application.isBatchMode
                && !Environment.GetCommandLineArgs().Any(a => a.StartsWith("-screen-", StringComparison.Ordinal));
            return new GameDisplay(new UnityWindow(), own ? saves : null);
        }
    }
}
