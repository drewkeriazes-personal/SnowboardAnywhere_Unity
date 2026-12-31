using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.Packs.SelfUpdate;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Picker;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The launch's update (<see cref="UpdateRun"/>), before the resort loads: a black screen while it asks (3 s at most),
    /// the update screen when there is a newer release, then a restart into it. In every other case the game just opens, and
    /// a try that failed is told on the menu. <see cref="UpdateGate"/> says which starts look at all.
    /// </summary>
    sealed class UpdateFlow : IDisposable
    {
        const string ToastId = "game-update";

        readonly GameAssets _assets;
        readonly List<string> _args = Environment.GetCommandLineArgs().Skip(1).ToList();
        readonly UpdateRun _update;
        GameObject _host;
        UiPanel _panel;
        UpdateScreen _screen;
        bool _restarting;

        /// <summary>the game must not open yet</summary>
        public bool Waiting { get; private set; }

        public UpdateFlow(bool test, GameAssets assets)
        {
            _assets = assets;
            var options = RunOptions.Current;
            bool driven = test || Application.isEditor || Application.isBatchMode;
            var install = options.Hosted && !driven ? Install() : null;
            if (install == null) return;
            if (options.Updated != null || options.UpdateFailed != null)
            {
                Task.Run(() => UpdateRun.Tidy(install.Folder, keepZip: options.UpdateFailed != null));
                return;
            }
            if (!UpdateGate.Allows(GateArgs(), options.Hosted, driven, GateUserDir())) return;
            var feed = Feed(install.Platform);
            if (feed == null) return;
            _update = new UpdateRun(install, feed, Application.version);
            _update.Start();
            Waiting = true;
        }

        // dataPath: <dir>/SnowboardAnywhere_Data on Windows, SnowboardAnywhere.app/Contents on a Mac
        static GameInstall Install() => Application.platform == RuntimePlatform.OSXPlayer
            ? MacInstall.Find(Path.GetFullPath(Application.dataPath))
            : (GameInstall)WindowsInstall.Find(Path.GetDirectoryName(Path.GetFullPath(Application.dataPath)));

#if SBA_UPDATE_TEST
        // only tools/release/package.mjs --update-test sets this define; check_zips.py refuses a release that holds the name
        static ReleaseFeed Feed(string platform) =>
            int.TryParse(Environment.GetEnvironmentVariable("SBA_UPDATE_FEED"), out int port) ? ReleaseFeed.Local(platform, port) : null;

        // the test keeps its log and its player folder apart from the player's
        IEnumerable<string> GateArgs() => _args.Where(a => a != "-logFile");
        static string GateUserDir() => null;
#else
        static ReleaseFeed Feed(string platform) => ReleaseFeed.GitHub(platform);
        IEnumerable<string> GateArgs() => _args;
        static string GateUserDir() => Environment.GetEnvironmentVariable("SBA_USER_DIR");
#endif

        /// <summary>once a frame while <see cref="Waiting"/></summary>
        public void Frame()
        {
            if (!Waiting || _restarting) return;
            var step = _update.Step;
            if (step == UpdateStep.Playing)
            {
                Play();
                return;
            }
            if (step == UpdateStep.Checking) return;
            if (_screen == null) ShowScreen();
            _screen.Show(step, _update.Received, _update.Release.Bytes);
            if (step != UpdateStep.Ready) return;
            if (_update.Restart(_args))
            {
                Debug.Log($"Update: {_update.Release.Version} is ready, restarting into it");
                _restarting = true;
                Application.Quit();
            }
            else Play();
        }

        void ShowScreen()
        {
            Debug.Log($"Update: {_update.Release.Version} is out, this is {Application.version}");
            _host = new GameObject("Update");
            var camera = _assets.NewCamera();
            camera.transform.SetParent(_host.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            _panel = new UiPanel(_host, false, camera);
            _screen = new UpdateScreen(_update.Release.Version, PlayNow);
            _panel.Root.Add(_screen.Root);
            MenuNav.Push(_screen.Nav);
        }

        void PlayNow()
        {
            if (_restarting) return;
            _update.PlayNow();
            Debug.Log("Update: put off, playing the installed version");
            Play();
        }

        void Play()
        {
            if (_update.Log != null) Debug.Log($"Update: {_update.Log}");
            Waiting = false;
            Dispose();
        }

        /// <summary>on the menu, once: the version that went in, or why one did not</summary>
        public void Tell(IToastView toasts)
        {
            string failed = _update?.Failure ?? RunOptions.Current.UpdateFailed;
            if (failed != null)
                toasts.Put(new ToastModel { id = ToastId, kind = ToastKind.failed, title = "The game could not update itself",
                    detail = $"You are playing {Application.version}. It tries again at the next start. ({failed})" });
            else if (RunOptions.Current.Updated is string version)
                toasts.Put(new ToastModel { id = ToastId, kind = ToastKind.ready, title = $"Updated to {version}" });
        }

        public void Dispose()
        {
            if (_screen != null) MenuNav.Pop(_screen.Nav);
            _screen = null;
            _panel?.Dispose();
            _panel = null;
            if (_host != null) UnityEngine.Object.Destroy(_host);
            _host = null;
        }
    }
}
