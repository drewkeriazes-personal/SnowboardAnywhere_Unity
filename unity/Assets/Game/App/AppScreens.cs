using System;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Picker;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The UI root, styled by Theme.uss, at CSS px times the device pixel ratio as the TS menu (Screen.dpi / 96: Windows
    /// display scaling, Retina; 1 for the stills, which compare against TS at a ratio of 1), times Settings > UI scale.
    /// <see cref="Viewport"/> marks it narrow or short, so the menus reflow as the window or the scale changes.
    /// <see cref="SrgbPanel"/> composites it onto the game's camera in sRGB, so its translucent fills match the browser's.
    /// </summary>
    sealed class UiPanel : IDisposable
    {
        public VisualElement Root { get; }
        readonly PanelSettings _settings;
        readonly float _dpr;
        readonly SrgbPanel _srgb;

        public UiPanel(GameObject host, bool still, Camera camera)
        {
            var doc = host.AddComponent<UIDocument>();
            _settings = ScriptableObject.CreateInstance<PanelSettings>();
            _settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            _settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _dpr = !still && Screen.dpi > 0 ? Screen.dpi / 96f : 1;
            _settings.scale = _dpr;
            _srgb = SrgbPanel.Attach(host, _settings, camera);
            doc.panelSettings = _settings;
            Root = doc.rootVisualElement;
            Viewport.Track(Root);
        }

        /// <summary>the camera the UI lies over: the one drawing the screen</summary>
        public Camera Camera { get => _srgb.Camera; set => _srgb.Camera = value; }

        public void SetUiScale(float uiScale) => _settings.scale = _dpr * uiScale;

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_srgb);
            UnityEngine.Object.Destroy(_settings);
        }
    }

    /// <summary>
    /// The screens over the resort, made once: the HUD, the pause menu, Settings and the toasts.
    /// <see cref="Stack"/> puts them on the panel with the menu and the map between them.
    /// </summary>
    sealed class AppScreens
    {
        public Hud Hud { get; }
        public PauseMenu Pause { get; }
        public SettingsScreen SettingsScreen { get; }
        public ToastStack Toasts { get; }
        public SongName Song { get; } = new SongName();

        public AppScreens(Settings settings, UserProfile profile, Action<string> onSetting)
        {
            Hud = new Hud();
            SettingsScreen = new SettingsScreen(settings)
            {
                exportSaves = () => SavesIO.Export(profile.Saves, System.IO.Path.Combine(Application.persistentDataPath, "exports")),
                importSaves = p => SavesIO.Import(p, profile.Saves),
                pickFile = SavesIO.PickFile,
            };
            Pause = new PauseMenu(settings, onSetting, () => Time.realtimeSinceStartup);
            SettingsScreen.peeked += on => Pause.el.style.opacity = on ? 0 : 1;
            Toasts = new ToastStack();
        }

        /// <summary>back to front: the HUD, the menu, the map, the pause menu, Settings, the song's name, the toasts</summary>
        public void Stack(UiPanel panel, VisualElement menu, VisualElement map)
        {
            foreach (var el in new[] { Hud.el, menu, map, Pause.el, SettingsScreen.el, Song.el, Toasts.el }) panel.Root.Add(el);
        }
    }
}
