using System;
using System.IO;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-455 (U-72): the settings and pause stills beside TS's (menucheck.mjs --shots). `-uiStill &lt;dir&gt;`: once the
    /// menu has been live 8 s, Settings over the menu on Camera as menucheck shoots it (settings-menu.png)
    /// and the Feature flags page (settings-flags.png), the What's new page (fun-menu.png), then RIDE free ride, 3 s down the hill,
    /// the pause menu (pause.png), the What's new page over it (fun-pause.png), then Settings over the game (settings-game.png), and quit.
    /// </summary>
    sealed class UiStill
    {
        readonly string dir;
        double t;
        int step;

        public UiStill(string dir) { this.dir = dir; Directory.CreateDirectory(dir); }

        void Shot(string name)
        {
            string p = Path.Combine(dir, name);
            ScreenCapture.CaptureScreenshot(p);
            Debug.Log($"UiStill: {p}");
        }

        /// <summary>once a frame after the menu is live</summary>
        public void Frame(App app, float dt)
        {
            t += dt;
            switch (step)
            {
                case 0: if (t > 8) { app.Menu.Pick(Mode.free); app.Menu.OpenSettingsFor("camera"); Next(); } break;
                case 1: if (t > 1) { Shot("settings-menu.png"); Next(); } break;
                case 2: if (t > 0.5) { app.SettingsScreen.OpenCat("graphics", true); Next(); } break;
                case 3: if (t > 1) { Shot("settings-graphics.png"); Next(); } break;
                case 4: if (t > 0.5) { app.SettingsScreen.OpenCat(SettingsRows.Flags, true); Next(); } break;
                case 5: if (t > 1) { Shot("settings-flags.png"); Next(); } break;
                case 6: if (t > 0.5) { app.SettingsScreen.Close(); app.OpenFun(); Next(); } break;
                case 7: if (t > 1) { Shot("fun-menu.png"); Next(); } break;
                case 8: if (t > 0.5) { app.Fun.Sheet.Close(); app.Menu.PressRide(); Next(); } break;
                case 9: if (t > 3) { app.Rides.OpenPause(); Next(); } break;
                case 10: if (t > 1) { Shot("pause.png"); Next(); } break;
                case 11: if (t > 0.5) { app.OpenFun(); Next(); } break;
                case 12: if (t > 1) { Shot("fun-pause.png"); Next(); } break;
                case 13: if (t > 0.5) { app.Fun.Sheet.Close(); app.SettingsFlow.OpenOverGame("camera"); Next(); } break;
                case 14: if (t > 1) { Shot("settings-game.png"); Next(); } break;
                case 15: if (t > 0.5) Application.Quit(); break;
            }
        }

        void Next() { step++; t = 0; }
    }
}
