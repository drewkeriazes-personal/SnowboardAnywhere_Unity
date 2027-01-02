using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>Every way the gear room's camera goes in a scene, as the views along it: for its stills and its test.</summary>
    public static class GearCameraPaths
    {
        const int Steps = 40;

        public static IEnumerable<(string Name, IEnumerable<CameraView> Views)> All(LocalScene scene)
        {
            var stops = new List<(string Name, CameraView View)>(Stops(scene));
            yield return ("the way in", Along(k => GearShots.WayIn(scene, stops[0].View, k)));
            foreach (var take in GearShots.Tour(scene)) yield return ("tour " + take.Name, Along(take.At));
            foreach (var a in stops)
                foreach (var b in stops)
                    if (a.Name != b.Name) yield return ($"{a.Name} to {b.Name}", Move(scene, a.View, b.View));
        }

        static IEnumerable<(string Name, CameraView View)> Stops(LocalScene scene)
        {
            foreach (GearStop stop in new[] { GearStop.Rider, GearStop.Board, GearStop.Goggles })
                yield return (stop.ToString(), GearShots.Stop(stop, GearPart.Whole, scene, false).View);
            foreach (GearPart part in new[] { GearPart.Head, GearPart.Top, GearPart.Hands, GearPart.Legs })
                yield return (part.ToString(), GearShots.Stop(GearStop.Outfit, part, scene, false).View);
        }

        static IEnumerable<CameraView> Along(Func<float, CameraView> at)
        {
            for (int i = 0; i <= Steps; i++) yield return at(i / (float)Steps);
        }

        static IEnumerable<CameraView> Move(LocalScene scene, CameraView from, CameraView to)
        {
            const float frame = 1 / 60f, settled = 1;
            var arm = new CameraArm(GearShots.StandX(scene), GearShots.StandZ);
            arm.Snap(from);
            for (float t = 0; t < settled; t += frame)
            {
                arm.Follow(to, frame);
                yield return arm.View;
            }
        }
    }
}
