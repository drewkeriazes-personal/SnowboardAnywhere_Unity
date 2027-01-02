using System;
using System.Collections;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// <see cref="GearStill"/>'s part for the local: each of his scenes (or the one -gearScene names) from the stops you see him
    /// from, his face, his hands and what he is at, caught at the moment it happens, and what the room costs with and without him.
    /// </summary>
    sealed class LocalStill
    {
        const float Settle = 1.6f;

        readonly GearStill _still;
        readonly App _app;

        public LocalStill(GearStill still, App app) => (_still, _app) = (still, app);

        GearStage Stage => _app.Gear.Stage;
        GearLocal Him => Stage.Local;

        public IEnumerator Visit(LocalScene scene)
        {
            string name = scene.ToString().ToLowerInvariant();
            _app.Gear.Scene = scene;
            yield return GearStill.Watch($"into the room, {name}", _app.OpenGear, () => _app.Gear.Ready);
            yield return new WaitForSecondsRealtime(Settle);
            yield return _still.Shot($"{name}-rider-stop");
            yield return GearStill.Cost($"{name}, rider stop");
            Him.Visible = false;
            yield return null;
            yield return GearStill.Cost($"{name}, the same without him");
            Him.Visible = true;
            yield return About(name);
            yield return Above(name);
            LocalSpot friend = LocalSpot.Friend, gamer = LocalSpot.Gamer, tube = LocalSpot.Television;
            yield return _still.From(Stage, Inside(friend.P(0.1f, 1.6f, 1.0f)), friend.P(0, 1.5f, 0), $"{name}-friend");
            yield return _still.From(Stage, gamer.P(0.1f, 0.95f, 0.85f), gamer.P(0, 0.55f, 0.05f), $"{name}-mate");
            yield return _still.From(Stage, tube.P(0.05f, 0.85f, -0.45f), tube.P(0, 0.35f, 0.6f), $"{name}-game");
            yield return _still.From(Stage, GearRoomShell.Fire + GearRoomShell.FireFacing * 0.9f + Vector3.up * 0.15f, GearRoomShell.Fire,
                $"{name}-fire");
            yield return _still.From(Stage, LocalSpot.Bar.P(0.9f, 1.6f, 2.5f), LocalSpot.Bar.P(0, 1.05f, 0.2f), $"{name}-bar");
            if (scene == LocalScene.Cheers) yield return Toast(name);
            else if (scene == LocalScene.Desk) yield return Desk(name);
            else if (scene >= LocalScene.Wax) yield return Bench(name);
            _app.Gear.Screen.Change("outfit.preset", 1);
            yield return Until(() => Him.Manners.Glance > 0.97f, 14);
            yield return Face(name + "-looks-over", -12);
            foreach (GearStop stop in new[] { GearStop.Outfit, GearStop.Goggles, GearStop.Board })
            {
                _app.Gear.Screen.Go(stop);
                yield return new WaitForSecondsRealtime(Settle);
                yield return _still.Shot($"{name}-{stop.ToString().ToLowerInvariant()}-stop");
            }
            yield return GearStill.Watch($"out of the room, {name}", _app.Gear.Leave, () => !_app.Gear.Open);
            _app.Gear.Scene = null;
        }

        /// <summary>the floor plan: straight down and without perspective, the roof and its beams cut away</summary>
        IEnumerator Above(string name)
        {
            const float high = 6, cut = 2.35f, behindMenu = 0.9f;
            var camera = Stage.Camera;
            float near = camera.nearClipPlane;
            (camera.orthographic, camera.orthographicSize, camera.nearClipPlane) = (true, 3.35f, high - cut);
            yield return _still.From(Stage, new Vector3(-behindMenu, high, -0.11f), new Vector3(-behindMenu, 0, -0.1f), $"{name}-above");
            (camera.orthographic, camera.nearClipPlane) = (false, near);
        }

        /// <summary>his face from the front and both sides, and all of him</summary>
        IEnumerator About(string name)
        {
            foreach (var (from, deg) in new[] { ("front", 0), ("three-quarter", -40), ("left", -85), ("right", 60) })
                yield return Face($"{name}-face-{from}", deg);
            var spot = LocalSpot.Of(Stage.Scene);
            foreach (var (from, x, z) in new[] { ("front", 0.5f, 2.3f), ("side", Stage.Scene == LocalScene.Cheers ? 1.5f : -1.9f, 0.9f) })
                yield return _still.From(Stage, Inside(spot.P(x, 1.4f, z)), spot.P(0, 0.8f, 0.2f), $"{name}-whole-{from}");
        }

        /// <summary>a place the walls leave for the camera</summary>
        static Vector3 Inside(Vector3 p) => new Vector3(Mathf.Clamp(p.x, -2.5f, 3.1f), p.y, Mathf.Clamp(p.z, -3, 2.8f));

        /// <summary>from `deg` round him, his own left negative</summary>
        IEnumerator Face(string name, float deg)
        {
            var spot = LocalSpot.Of(Stage.Scene);
            var eyes = Stage.Camera.transform.parent.InverseTransformPoint(Him.Head) + Vector3.down * 0.02f;
            yield return _still.From(Stage, Inside(eyes + spot.Turn * Quaternion.Euler(0, deg, 0) * new Vector3(0, 0.02f, 0.62f)), eyes,
                name);
        }

        IEnumerator Toast(string name)
        {
            yield return Until(() => Him.Toast.Raise > 0.5f, 40);
            yield return _still.Shot($"{name}-raise");
            yield return Until(() => Him.Toast.Raise > 0.985f, 5);
            yield return _still.Shot($"{name}-clink");
            Debug.Log($"GearStill: the mugs' middles {Him.Apart(Stage.Yeti) * 100:0.0} cm apart as they touch, "
                + $"{GearLocal.Touching * 100:0.0} wanted; short {Him.Short(Stage.Yeti)}");
            yield return Until(() => Him.Toast.Sip > 0.97f, 5);
            yield return Face($"{name}-sip", -35);
            yield return Until(() => Him.Toast.Sip < 0.01f && Him.Manners.Sip > 0.97f, 60);
            yield return Face($"{name}-sip-side", -80);
            yield return Until(() => Him.Toast.Raise > 0.985f, 90);
            yield return _still.From(Stage, new Vector3(0.67f, 1.45f, 1.1f), new Vector3(0.84f, 1.15f, 2.2f), $"{name}-clink-close");
        }

        IEnumerator Desk(string name)
        {
            var spot = LocalSpot.Of(LocalScene.Desk);
            yield return Until(() => Him.Manners.Typing > 0.97f, 40);
            yield return _still.From(Stage, spot.P(-0.35f, 1.3f, 0.15f), spot.P(0, 0.75f, 0.5f), $"{name}-typing");
            yield return Until(() => Him.Manners.Mousing > 0.97f, 40);
            yield return _still.From(Stage, spot.P(0.5f, 1.2f, 0.1f), spot.P(0.2f, 0.75f, 0.5f), $"{name}-mouse");
            yield return _still.From(Stage, GearRoomShell.MenuScreen + spot.D(0.34f, 0.16f, -0.42f), GearRoomShell.MenuScreen,
                $"{name}-menu-screen");
            yield return _still.From(Stage, GearRoomShell.MountainScreen + new Vector3(-0.1f, 0.05f, -0.8f), GearRoomShell.MountainScreen,
                $"{name}-mountain-screen");
            yield return Until(() => Him.Manners.Leaning > 0.97f, 40);
            yield return _still.Shot($"{name}-leans-back");
        }

        IEnumerator Bench(string name)
        {
            var spot = LocalSpot.Of(LocalScene.Wax);
            var work = GearRoomShell.BenchWork;
            foreach (float at in new[] { -0.9f, 0.9f })
            {
                yield return Until(() => Him.Manners.Lifted < 0.05f && Him.Manners.Stroke * at > 0.8f, 40);
                yield return _still.From(Stage, work + spot.D(-0.35f, 0.5f, 0.35f), work, $"{name}-stroke-{(at < 0 ? "left" : "right")}");
            }
            yield return _still.From(Stage, work + spot.D(0.9f, 0.85f, 1.1f), work, $"{name}-bench");
            yield return Until(() => Him.Manners.Lifted > 0.95f, 40);
            yield return _still.From(Stage, Inside(spot.P(1.1f, 1.5f, 0.6f)), spot.P(0, 1.2f, 0.2f), $"{name}-checks");
        }

        static IEnumerator Until(Func<bool> done, float most)
        {
            float from = Time.realtimeSinceStartup;
            while (!done() && Time.realtimeSinceStartup - from < most) yield return null;
            if (!done()) Debug.LogError("GearStill: a moment of the local's never came");
        }
    }
}
