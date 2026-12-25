using System;
using System.IO;
using System.Net.Http;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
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
            Packs = new PackLibrary(Path.Combine(user, "packs"), new[] { dev }, http, ShippedContract.Formats,
                Environment.GetEnvironmentVariable("SBA_CATALOG"));
            Saves = FileSaveStore.inFolder(user);
        }

        /// <summary>the picker's choice, else the last resort ridden, else the default, else any pack on disk (synth last); null with none</summary>
        public string PickResort(string picked, string fallback) =>
            ResortChoice.PickResort(picked, Saves.getItem(LastPack), fallback, Packs.Local().Keys);

        public void Ridden(string slug) => Saves.setItem(LastPack, slug);

        /// <summary>
        /// the saved settings with the command line over them, as TS Game.ts. The TS defaults in a test profile, and for a
        /// <paramref name="still"/> of a player who has saved none, so their pictures hold one day
        /// </summary>
        public Settings LoadSettings(GameOptions opt, bool still)
        {
            bool fixedDay = IsTest || (still && Saves.getItem(Settings.KEY) == null);
            return ResortChoice.WithCommandLine(fixedDay ? Settings.TsDefaults() : Settings.Load(Saves), opt);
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

    /// <summary>A resort opened to ride: its pack stream and where RIDE starts (the pack's meta.start, TS Session.ts)</summary>
    sealed class Resort
    {
        public string Slug { get; }
        public PackStream Stream { get; }
        public SnowboardAnywhere.Pack.PackReader Pack => Stream.Reader;
        /// <summary>
        /// the resort start, on snow the first step reads (a fresh TS Rider's surface is not groomed, and Rider.reset
        /// leaves it)
        /// </summary>
        public StartPoint Start { get; }
        public string Name => Pack.Meta.Name ?? Slug;

        Resort(string slug, PackStream stream)
        {
            Slug = slug;
            Stream = stream;
            var m = stream.Reader.Meta;
            Start = new StartPoint { X = m.StartX, Y = m.StartY, Heading = m.StartHeading };
        }

        /// <summary>
        /// The resort at <paramref name="slug"/>. False when there is no slug or it does not load (TS: any load error goes
        /// to the first-run screen, <paramref name="error"/> saying why).
        /// </summary>
        public static bool TryOpen(PackLibrary packs, string slug, out Resort resort, out string error)
        {
            resort = null;
            error = null;
            if (slug == null) return false;
            try
            {
                resort = Open(packs, slug);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"App: {slug} did not load: {e.Message}");
                error = e.Message;
                return false;
            }
        }

        static Resort Open(PackLibrary packs, string slug)
        {
            if (packs.Find(slug) is not string dir) throw new DirectoryNotFoundException($"{slug} is not on this PC: download it below");
            var stream = PackStream.Open(slug, dir);
            // the pack format requires a start; TS reads it unguarded (Session.ts), so a pack without one fails to load there too
            if (!stream.Reader.Meta.HasStart) throw new InvalidDataException($"{slug} has no start (meta.json start)");
            return new Resort(slug, stream);
        }
    }
}
