using System;
using System.Globalization;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-456 (U-73): the HUD stills beside TS's. `-hudStill &lt;png&gt; [-hudStillAt &lt;s&gt;] [-hudStillMode free|trial|outrun]`:
    /// once the menu is live, RIDE in that mode (default free), hold tuck (W) for that long (default 12 s), save the HUD
    /// mid-ride to &lt;png&gt;, close the run so the run card shows, save it to &lt;png&gt; with "-card" before the extension, and quit.
    /// </summary>
    sealed class HudStill
    {
        public readonly Mode mode = Mode.free;
        readonly string path;
        readonly float at = 12;
        double t;
        int step;

        HudStill(string[] args, int i)
        {
            path = args[i + 1];
            int k = Array.IndexOf(args, "-hudStillAt");
            if (k >= 0 && k + 1 < args.Length) at = float.Parse(args[k + 1], CultureInfo.InvariantCulture);
            k = Array.IndexOf(args, "-hudStillMode");
            if (k >= 0 && k + 1 < args.Length) mode = (Mode)Enum.Parse(typeof(Mode), args[k + 1]);
        }

        public static HudStill FromArgs(string[] args)
        {
            int i = Array.IndexOf(args, "-hudStill");
            return i >= 0 && i + 1 < args.Length ? new HudStill(args, i) : null;
        }

        /// <summary>the scripted hands: tuck straight down</summary>
        public void Drive(Sim.Input i) { i.tuck = true; i.steer = 0; }

        /// <summary>once a ride frame, after the HUD</summary>
        public void Frame(App app, double dt)
        {
            t += dt;
            if (step == 0 && t >= at) { Shot(path, app); app.runStats.end(); step = 1; t = 0; }
            else if (step == 1 && t >= 1) { Shot(path.Insert(path.Length - System.IO.Path.GetExtension(path).Length, "-card"), app); step = 2; t = 0; }
            else if (step == 2 && t >= 0.5) Application.Quit();
        }

        static void Shot(string p, App app)
        {
            ScreenCapture.CaptureScreenshot(p);
            Debug.Log($"App: HUD still {p}, run card {(app.hud.runCardShown ? "shown" : "not shown")}, line: {app.hud.lineText.Replace('\n', '|')}");
        }
    }
}
