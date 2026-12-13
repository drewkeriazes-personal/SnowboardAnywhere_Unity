using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The player's folder: the installed packs (`packs/`, with the dev packs folder read after them), the saves, the
    /// settings, and which resort Start opens. SBA_USER_DIR stands in for persistentDataPath. A test profile
    /// uses a fresh temp folder, deleted on Dispose, and the TS default settings, never saved.
    /// </summary>
    sealed class UserProfile : IDisposable
    {
        const string LastPack = "lastPack";

        public PackLibrary Packs { get; }
        public FileSaveStore Saves { get; }
        /// <summary>the player's folder (SBA_USER_DIR, a test's temp folder, or persistentDataPath)</summary>
        public string Dir { get; }
        bool IsTest { get; }
        readonly string _tempDir;

        public UserProfile(bool test, string packsDir, HttpClient http)
        {
            IsTest = test;
            string user = Environment.GetEnvironmentVariable("SBA_USER_DIR");
            if (string.IsNullOrEmpty(user) && test)
                user = _tempDir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "SnowboardAnywhere-test-" + Guid.NewGuid().ToString("N"))).FullName;
            if (string.IsNullOrEmpty(user)) user = Application.persistentDataPath;
            Dir = user;
            string dev = string.IsNullOrEmpty(packsDir) ? PackStream.DefaultPacksDir() : packsDir;
            Packs = new PackLibrary(Path.Combine(user, "packs"), new[] { dev }, http, Environment.GetEnvironmentVariable("SBA_CATALOG"));
            Saves = FileSaveStore.inFolder(user);
        }

        /// <summary>the picker's choice, else the last resort ridden, else the default, else any pack on disk (synth last); null with none</summary>
        public string PickResort(string picked, string fallback)
        {
            var local = Packs.Local();
            return picked ?? new[] { Saves.getItem(LastPack), fallback }
                .Concat(local.Keys.OrderBy(k => k == "synth").ThenBy(k => k, StringComparer.Ordinal))
                .FirstOrDefault(k => k != null && local.ContainsKey(k));
        }

        public void Ridden(string slug) => Saves.setItem(LastPack, slug);

        /// <summary>the saved settings (the TS defaults in a test profile) with the command line over them, as TS Game.ts</summary>
        public Settings LoadSettings(GameOptions opt)
        {
            var s = IsTest ? Settings.Defaults() : Settings.Load(Saves);
            if (opt.Rider != null) s["discipline"] = opt.Rider;
            if (opt.Lens != null) s["goggleLens"] = opt.Lens;
            if (opt.Stance != null) s["stance"] = opt.Stance;
            if (opt.LowGfx) { s["quality"] = "low"; s["shadows"] = false; s["treeDensity"] = 0.3; s["forestDensity"] = 0.35; s["pixelRatio"] = 1.0; }
            return s;
        }

        public void SaveSettings(Settings s)
        {
            if (!IsTest) s.Save(Saves);
        }

        public void Dispose()
        {
            Packs.CancelAll();
            if (_tempDir == null) return;
            try { Directory.Delete(_tempDir, true); }
            catch (IOException e) { Debug.LogWarning($"App: test profile {_tempDir} not deleted: {e.Message}"); } // a temp folder; the OS clears it later
        }
    }

    /// <summary>A resort opened to ride: its pack stream and the run RIDE starts at</summary>
    sealed class Resort
    {
        public string Slug { get; }
        public PackStream Stream { get; }
        public SnowboardAnywhere.Pack.PackReader Pack => Stream.Reader;
        public string StartRun { get; }
        public RunStart Start { get; }
        public string Name => Pack.Meta.Name ?? Slug;

        Resort(string slug, PackStream stream, string startRun, RunStart start)
        {
            Slug = slug;
            Stream = stream;
            StartRun = startRun;
            Start = start;
        }

        /// <summary>
        /// The resort at <paramref name="slug"/>, starting at <paramref name="startRun"/> or, where it has none, its highest
        /// named run. False when there is no slug or it does not load (TS: any load error goes to the first-run screen,
        /// <paramref name="error"/> saying why).
        /// </summary>
        public static bool TryOpen(PackLibrary packs, string slug, string startRun, out Resort resort, out string error)
        {
            resort = null;
            error = null;
            if (slug == null) return false;
            try
            {
                resort = Open(packs, slug, startRun);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"App: {slug} did not load: {e.Message}");
                error = e.Message;
                return false;
            }
        }

        static Resort Open(PackLibrary packs, string slug, string startRun)
        {
            if (packs.Find(slug) is not string dir) throw new DirectoryNotFoundException($"{slug} is not on this PC: download it below");
            var stream = PackStream.Open(slug, dir);
            var f = stream.Reader.Features;
            if (RunStart.Find(f, startRun) == null) startRun = TopRun(f) ?? startRun;
            var start = RunStart.Find(f, startRun) ?? throw new InvalidDataException($"{slug} has no named run to start at");
            return new Resort(slug, stream, startRun, start);
        }

        static string TopRun(SnowboardAnywhere.Pack.Features f) => f.Runs
            .Where(r => !r.Area && !string.IsNullOrEmpty(r.Name) && r.Points != null && r.Points.Length >= 2)
            .OrderByDescending(r => r.Points.Max(p => p.Length > 2 ? p[2] : 0)).FirstOrDefault()?.Name;
    }
}
