using System;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.UI.Picker;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// No resort to load (TS BUG-105): the first-run screen over the plain background, whose download reloads
    /// into the resort. It ignores Settings > UI scale, as TS Game.ts shows it before applyUiScale.
    /// </summary>
    sealed class FirstRunFlow : IDisposable
    {
        public FirstRun Screen { get; }
        readonly UiPanel _panel;
        readonly ScreenStill _still;
        double _t;

        /// <summary><paramref name="error"/> says why a picked resort did not load (null: there was none)</summary>
        public FirstRunFlow(GameObject host, GameAssets assets, UserProfile profile, Action<string> switchResort, string error,
            AppArgs args, ResortBuilds builds)
        {
            var cam = assets.NewCamera();
            cam.clearFlags = CameraClearFlags.SolidColor;
            Screen = new FirstRun(profile.Packs, profile.Saves, switchResort, error, builds, GameOptions.Current.Get);
            _panel = new UiPanel(host, args.AnyStill, cam);
            _panel.Root.Add(Screen.el);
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
            Screen.picker.Close(); // its MenuNav screen must not outlive the scene
            _panel.Dispose();
        }
    }
}
