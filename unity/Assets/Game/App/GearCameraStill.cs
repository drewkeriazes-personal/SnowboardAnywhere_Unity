using System;
using System.Collections;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// <see cref="GearStill"/>'s part for the camera: in one of the local's scenes every stop with the menu over it, moments of
    /// the way in and of two moves, and each shot of the tour. The log has how near every path comes to anything.
    /// </summary>
    sealed class GearCameraStill
    {
        const float Settle = 1.6f;
        const int Steps = 7;

        readonly GearStill _still;
        readonly App _app;

        public GearCameraStill(GearStill still, App app) => (_still, _app) = (still, app);

        GearStage Stage => _app.Gear.Stage;
        GearScreen Screen => _app.Gear.Screen;

        public IEnumerator Visit(LocalScene scene)
        {
            string name = scene.ToString().ToLowerInvariant();
            _app.Gear.Scene = scene;
            yield return GearStill.Watch($"into the room, {name}", _app.OpenGear, () => _app.Gear.Ready);
            yield return new WaitForSecondsRealtime(Settle);
            yield return Try(); // TEMP
            yield return _still.Shot($"{name}-stop-rider");
            foreach (var (row, part) in new[] { ("outfit.head", "head"), ("outfit.jacket", "top"), ("outfit.gloves", "hands"),
                ("outfit.pants", "legs") })
            {
                if (Screen.stop != GearStop.Outfit) Screen.Go(GearStop.Outfit);
                Screen.nav.Focus(Screen.el.Q("g-" + row));
                yield return new WaitForSecondsRealtime(Settle);
                yield return _still.Shot($"{name}-stop-{part}");
            }
            Screen.Go(GearStop.Goggles);
            yield return new WaitForSecondsRealtime(Settle);
            yield return _still.Shot($"{name}-stop-goggles");
            yield return Going($"{name}-goggles-to-board", GearStop.Board);
            yield return _still.Shot($"{name}-stop-board");
            yield return Going($"{name}-board-to-rider", GearStop.Rider);

            Screen.Panel(false);
            for (int i = 0; i <= Steps; i++) yield return At(Stage.Eye.OnTheWayIn(i / (float)Steps), $"{name}-way-in-{i}");
            var tour = GearShots.Tour(scene);
            for (int i = 0; i < tour.Length; i++)
            {
                float from = Time.realtimeSinceStartup;
                while (tour[i].Name == GearShots.Clink && Stage.Local.Toast.Raise < 0.985f && Time.realtimeSinceStartup - from < 90)
                    yield return null;
                foreach (float along in new[] { 0, 0.5f, 1 })
                    yield return At(Stage.Eye.OnTour(i, along), $"{name}-tour-{i}-{tour[i].Name}-{along * 2:0}");
            }
            if (scene == LocalScene.Desk)
                yield return _still.From(Stage, GearRoomShell.MenuScreen + new Vector3(-0.48f, 0.01f, 0), GearRoomShell.MenuScreen, "desk-editor");
            Near(name, scene);
            yield return GearStill.Watch($"out of the room, {name}", _app.Gear.Leave, () => !_app.Gear.Open);
            _app.Gear.Scene = null;
        }

        IEnumerator At(CameraView view, string name)
        {
            Stage.Eye.Place(view);
            yield return _still.Shot(name);
        }

        IEnumerator Going(string name, GearStop to)
        {
            Screen.Go(to);
            for (int i = 0; i <= Steps; i++)
            {
                yield return _still.Shot($"{name}-{i}");
                yield return new WaitForSecondsRealtime(0.05f);
            }
            yield return new WaitForSecondsRealtime(Settle);
        }

        void Near(string name, LocalScene scene)
        {
            var room = new GearClearance(Stage.Camera.transform.parent);
            foreach (var (path, views) in GearCameraPaths.All(scene))
            {
                var (m, of) = room.Nearest(views);
                Debug.Log(FormattableString.Invariant($"GearStill: near, {name}, {path}: {m * 100:0} cm from {of}"));
            }
        }

        IEnumerator Try() // TEMP
        {
            string file = Environment.GetEnvironmentVariable("SBA_TRY");
            if (string.IsNullOrEmpty(file)) yield break;
            string here = Stage.Scene.ToString().ToLowerInvariant();
            foreach (string line in System.IO.File.ReadAllLines(file))
            {
                var w = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length < 10 || w[0] != here && w[0] != "*") continue;
                float F(int i) => float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture);
                if (w[2] == "-") Screen.Panel(false);
                else
                {
                    Screen.Panel(true);
                    var stop = (GearStop)Enum.Parse(typeof(GearStop), w[2]);
                    if (Screen.stop != stop) Screen.Go(stop);
                }
                GearStage.TryFacing = w.Length > 10 ? F(10) : (float?)null;
                if (w.Length > 10) yield return new WaitForSecondsRealtime(1.5f);
                yield return null;
                yield return At(new CameraView(F(3), F(4), F(5), F(6), F(7), F(8), F(9)), "try-" + w[1]);
            }
            GearStage.TryFacing = null;
            Application.Quit();
            yield return new WaitForSecondsRealtime(99);
        }
    }
}
