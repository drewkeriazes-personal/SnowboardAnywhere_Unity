using System;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.UI.Picker;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// No resort to load (TS BUG-105): the first-run screen over the plain background, whose download reloads
    /// into the resort. It ignores Settings > UI scale, as TS Game.ts shows it before applyUiScale. It has the release
    /// toasts too (TS Game.ts makes them before the first-run check), riding no resort: a maintainer's build that turns
    /// Published downloads on its own and its toast offers Ride.
    /// </summary>
    sealed class FirstRunFlow : IDisposable
    {
        public FirstRun Screen { get; }
        readonly UiPanel _panel;
        readonly ScreenStill _still;
        readonly ReleaseToasts _releases;
        double _t;

        /// <summary><paramref name="error"/> says why a picked resort did not load (null: there was none)</summary>
        public FirstRunFlow(GameObject host, GameAssets assets, UserProfile profile, Action<string> switchResort, string error,
            AppArgs args, ResortBuilds builds)
        {
            var cam = assets.NewCamera();
            cam.clearFlags = CameraClearFlags.SolidColor;
            Screen = new FirstRun(profile.Packs, profile.Saves, switchResort, error, builds, RunOptions.Current.Get);
            _panel = new UiPanel(host, args.AnyStill, cam);
            _panel.Root.Add(Screen.el);
            var toasts = new ToastStack();
            _panel.Root.Add(toasts.el); // after the screen, so the toasts draw over the picker
            _releases = new ReleaseToasts(profile.Packs, toasts, profile.Saves, () => "", switchResort);
            _releases.Installed += _ => Screen.picker.Reload();
            if (builds != null) builds.Watch.Changed += (all, changes) => _releases.Changed(changes);
            _ = _releases.CheckStale();
            _still = args.MenuStill;
            Screen.Load();
        }

        public void Frame(float dt)
        {
            _t += dt;
            _still?.Frame(_t, "FirstRun");
        }

        public void Dispose()
        {
            _releases.Stop(); // the reloaded scene makes its own: these must not install or ride on
            Screen.picker.Close(); // its MenuNav screen must not outlive the scene
            _panel.Dispose();
        }
    }
}
