using System;
using System.IO;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-455 (U-72): the settings and pause stills beside TS's (menucheck.mjs --shots). `-uiStill &lt;dir&gt;`: once the
    /// menu has been live 8 s, Settings over the menu (settings-menu.png), then RIDE free ride, 3 s down the hill, the
    /// pause menu (pause.png), then Settings over the game on Graphics (settings-game.png), and quit.
    /// </summary>
    sealed class UiStill
    {
        readonly string dir;
        double t;
        int step;

        UiStill(string dir) { this.dir = dir; Directory.CreateDirectory(dir); }

        public static UiStill FromArgs(string[] args)
        {
            int i = Array.IndexOf(args, "-uiStill");
            return i >= 0 && i + 1 < args.Length ? new UiStill(args[i + 1]) : null;
        }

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
                case 0: if (t > 8) { app.menu.Pick(Mode.free); app.settingsScreen.Open(new SettingsOpen { cat = "gameplay" }); Next(); } break;
                case 1: if (t > 1) { Shot("settings-menu.png"); Next(); } break;
                case 2: if (t > 0.5) { app.settingsScreen.Close(); app.menu.PressRide(); Next(); } break;
                case 3: if (t > 3) { app.OpenPause(); Next(); } break;
                case 4: if (t > 1) { Shot("pause.png"); Next(); } break;
                case 5: if (t > 0.5) { app.OpenSettingsOverGame("graphics"); Next(); } break;
                case 6: if (t > 1) { Shot("settings-game.png"); Next(); } break;
                case 7: if (t > 0.5) Application.Quit(); break;
            }
        }

        void Next() { step++; t = 0; }
    }
}
