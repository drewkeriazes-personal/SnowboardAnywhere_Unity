// The menu's generated riders for a pack (MapPacker's attract stage). From the repo root, the project closed in the Editor:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity
//     -executeMethod SnowboardAnywhere.Game.EditorTools.AttractRideTool.Run -logFile - -pack <slug> [-packs <dir>]
//     [-variants 3] [-riders 2]
// Rides the start run from the menu shot's point of view and writes the takes into the pack's attract/ (AttractRide).
// Exits 0 when every variant rode clean, 1 on a crash, a skipped variant or no start run, 2 when the pack can't take them.
using System;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTools
{
    public static class AttractRideTool
    {
        public static void Run()
        {
            int code = 1;
            try { code = Ride(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Ride()
        {
            var args = CommandArgs.Current;
            string slug = RunOptions.Current.PackOr(null) ?? throw new ArgumentException("give -pack <slug>");
            int riders = Math.Max(1, (int)Math.Round(args.Number("-riders", GhostLineTuning.Riders)));
            int variants = Math.Max(1, (int)Math.Round(args.Number("-variants", GhostLineTuning.Variants)));
            var stream = PackStream.Open(slug);
            var pack = stream.Reader;
            string refusal = AttractRide.Refusal(pack.Dir);
            if (refusal != null) { Debug.Log($"AttractRide: {slug}: {refusal}"); return 2; }

            // the pack's own generated menu (never the game's hand-made one), at the pose where the menu goes live
            var shot = AttractContent.Load(pack, null).shots[0];
            var pose = shot.Pose(0);
            var session = new RideSession(stream);
            var view = new ShotView(pose, stream.GroundNow(pose.x, pose.y), session.RiderGround);
            Debug.Log($"AttractRide: {slug} build {pack.Meta.Build}, shot {shot.id}, {pack.Meta.StartRun ?? "no run"} from the start; " +
                $"{variants} variants of {riders} riders");
            var (_, _, problems) = AttractRide.Run(session, view, shot.id, riders, variants, line => Debug.Log("AttractRide: " + line));
            Debug.Log(problems > 0 ? $"AttractRide: {problems} thing(s) to look at (above)" : "AttractRide: ok");
            return problems > 0 ? 1 : 0;
        }
    }
}
