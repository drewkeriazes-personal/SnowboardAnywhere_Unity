using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>Playing: open the installed game, with or without a <see cref="UpdateRun.Failure"/> to tell</summary>
    public enum UpdateStep { Checking, Downloading, Unpacking, Ready, Playing }

    /// <summary>
    /// One launch's update, off the main thread: ask for a newer release, download and unpack it beside the game, then
    /// <see cref="Restart"/>. Until that call the installed game is untouched, so every failure ends in
    /// <see cref="UpdateStep.Playing"/>. The screen reads the state; it is written by one task at a time.
    /// </summary>
    public sealed class UpdateRun : IDisposable
    {
        /// <summary>the longest a launch waits to hear whether there is a newer release</summary>
        public const int CheckCapMs = 3000;

        readonly GameInstall _install;
        readonly ReleaseFeed _feed;
        readonly string _installed;
        readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        volatile int _step = (int)UpdateStep.Checking;
        volatile NewRelease _release;
        volatile string _failure;
        long _received;
        FileStream _lock;

        public UpdateStep Step => (UpdateStep)_step;
        /// <summary>null until a newer release is found</summary>
        public NewRelease Release => _release;
        /// <summary>why the newer release did not go in; null when there is none, or the check itself did not get through</summary>
        public string Failure => _failure;
        public long Received => Interlocked.Read(ref _received);
        /// <summary>a line for the log: why there is no update; null when there is one</summary>
        public string Log { get; private set; }

        public UpdateRun(GameInstall install, ReleaseFeed feed, string installed)
        {
            _install = install;
            _feed = feed;
            _installed = installed;
        }

        public Task Start(int capMs = CheckCapMs) => Task.Run(() => Run(capMs));

        async Task Run(int capMs)
        {
            try
            {
                _release = await _feed.Newer(_installed, capMs).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Log = $"no update check: {e.Message}";
                _step = (int)UpdateStep.Playing;
                return;
            }
            if (_release == null)
            {
                Log = $"{_installed} is the latest release";
                _step = (int)UpdateStep.Playing;
                Tidy(_install.Folder);
                return;
            }
            try
            {
                await Prepare().ConfigureAwait(false);
                _step = (int)UpdateStep.Ready;
            }
            catch (Exception e)
            {
                DropUnpacked(e);
                LetGo();
                if (!_cancel.IsCancellationRequested) _failure = e.Message;
                Log = $"{_release.Version} was not installed: {e.Message}";
                _step = (int)UpdateStep.Playing;
            }
        }

        async Task Prepare()
        {
            _step = (int)UpdateStep.Downloading;
            if (_install.Refusal is { } why) throw new IOException(why);
            var folder = _install.Folder;
            // held from here to the game's exit, so a second copy of the game started meanwhile leaves the folder alone
            _lock = folder.TryLock() ?? throw new IOException("another copy of the game is updating");
            folder.Clear(keep: _release.ZipName);
            string zip = await _feed.Download(_release, folder.Dir, got => Interlocked.Exchange(ref _received, got), _cancel.Token)
                .ConfigureAwait(false);
            _step = (int)UpdateStep.Unpacking;
            _install.Unpack(zip, _release.Top, _cancel.Token);
            _cancel.Token.ThrowIfCancellationRequested();
        }

        /// <summary>the space back for the session that follows; the zip stays for the next start unless the disk is full</summary>
        void DropUnpacked(Exception why)
        {
            if (_lock == null) return;
            const int handleDiskFull = unchecked((int)0x80070027), diskFull = unchecked((int)0x80070070);
            try { _install.Folder.Clear(why.HResult == diskFull || why.HResult == handleDiskFull ? null : _release.ZipName); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        /// <summary>the player would rather play now: the installed game opens and what was downloaded is dropped</summary>
        public void PlayNow() => _cancel.Cancel();

        /// <summary>true when the caller must quit the game now; false when the update could not start and the game plays on</summary>
        public bool Restart(IEnumerable<string> args)
        {
            try
            {
                _install.Restart(_release.Version, args);
                return true;
            }
            catch (Exception e)
            {
                LetGo();
                _failure = e.Message;
                Log = $"{_release.Version} was not installed: {e.Message}";
                _step = (int)UpdateStep.Playing;
                return false;
            }
        }

        public void Dispose() => LetGo();

        void LetGo()
        {
            _lock?.Dispose();
            _lock = null;
        }

        /// <summary>
        /// What an update left behind, deleted; a failed one's checked zip stays (<paramref name="keepZip"/>) for the next
        /// start. The helper that started the game may still be closing, so it tries for a few seconds.
        /// </summary>
        public static void Tidy(UpdateFolder folder, bool keepZip = false, int tries = 6, int waitMs = 1000)
        {
            for (int i = 0; i < tries; i++)
            {
                if (i > 0) Thread.Sleep(waitMs);
                try
                {
                    if (!Directory.Exists(folder.Dir) || UpdateFolder.IsLink(folder.Dir)) return;
                    using (var held = folder.TryLock())
                    {
                        if (held == null) continue;
                        string[] zips = keepZip ? Directory.GetFiles(folder.Dir, "*.zip") : Array.Empty<string>();
                        folder.Clear(zips.Length > 0 ? Path.GetFileName(zips[0]) : null);
                        if (zips.Length > 0) return;
                    }
                    Directory.Delete(folder.Dir, true);
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
        }
    }
}
