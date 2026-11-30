using System;
using System.Collections.Generic;
using System.Globalization;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-456 (U-73): the HUD stills beside TS's. `-hudStill &lt;png&gt; [-hudStillAt &lt;s&gt;] [-hudStillMode free|trial|outrun]`:
    /// once the menu is live, RIDE in that mode (default free), hold tuck (W) for that long (default 12 s), save the HUD
    /// mid-ride to &lt;png&gt;, then show the run card for `Sample` (the summary the TS still is given too, so the two cards
    /// show the same fields) and save it to &lt;png&gt; with "-card" before the extension, and quit.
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
            // a capture takes the frame's end: the card goes up the frame after
            if (step == 0 && t >= at) { Shot(path, app); step = 1; t = 0; }
            else if (step == 1) { app.hud.ShowRunCard(Sample(), app.metric); step = 2; t = 0; }
            else if (step == 2 && t >= 1) { Shot(path.Insert(path.Length - System.IO.Path.GetExtension(path).Length, "-card"), app); step = 3; t = 0; }
            else if (step == 3 && t >= 0.5) Application.Quit();
        }

        /// <summary>a run card with every field and both PB badges (the U-73 fixture's first hand-made card) and an S-bend line</summary>
        static RunSummary Sample()
        {
            var line = new List<double[]>();
            for (int i = 0; i <= 20; i++) line.Add(new[] { 60 * Math.Sin(i / 3.0), -40.0 * i });
            return new RunSummary
            {
                names = new List<string> { "Born Free", "Simba", "Lionsway" }, time = 754.6, topSpeed = 21.37, distance = 3456.7, vertical = 912.4,
                maxAir = 2.349, maxDrop = 7.86, maxG = 1.849, pbTime = true, pbSpeed = true, line = line,
                day = new DayTotals { vertical = 4321.9, runs = 5, lifts = 4 },
            };
        }

        static void Shot(string p, App app)
        {
            ScreenCapture.CaptureScreenshot(p);
            Debug.Log($"App: HUD still {p}, run card {(app.hud.runCardShown ? "shown" : "not shown")}, line: {app.hud.lineText.Replace('\n', '|')}");
        }
    }
}
