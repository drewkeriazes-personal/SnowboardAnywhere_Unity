using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Packs
{
    public enum ToastKind { downloading, ready, update, blocked, failed, noChange, local }

    /// <summary>what one toast says; id: the build's run id (or BUG-175's slug@build), so a story has one toast</summary>
    public sealed class ToastModel
    {
        public string id, title, detail, linkHref, linkText, actionLabel, altLabel;
        public ToastKind kind;
        public bool preview;
        public Action action, alt;
    }

    public interface IToastView
    {
        /// <summary>show or update the toast with this id</summary>
        void Put(ToastModel m);
        void Drop(string id);
    }

    /// <summary>
    /// FEAT-457 (U-74): TS ui/ReleaseToast.ts. When a maintainer's build is published the pack downloads on its own and a
    /// toast says it is ready, with Ride; the resort being ridden is not swapped under the game, its toast offers Download
    /// and ride. A pack in another format says needs rebuild or a newer game, with no Ride. A No change or Failed build gets
    /// a toast too. BUG-140: a pack this game did not install is never replaced on its own: Replace or Keep mine. BUG-175
    /// (<see cref="CheckStale"/>): once at start, a pack built or copied in here that is older than the published one gets
    /// the same choice, once per published build. A newer release of the resort being ridden (<see cref="Offer"/>): Download
    /// and ride, or Later, once per version and only on the menu; Change resort keeps offering it (<see cref="Update"/>).
    /// Announced ids are kept in the save store (`releaseToasts`), so a restart does not say a story again. The builds come
    /// from <see cref="BuildWatch"/> (<see cref="Changed"/>).
    /// </summary>
    public sealed class ReleaseToasts
    {
        public const string ANNOUNCED_KEY = "releaseToasts";
        public static readonly TimeSpan RECENT = TimeSpan.FromHours(1);
        public const int JOB_POLL_MS = 1000, CATALOG_RETRY_MS = 30000, CATALOG_RETRIES = 4, ANNOUNCED_MAX = 50;

        readonly PackLibrary lib;
        readonly IToastView view;
        readonly ISaveStore store;
        readonly Func<string> current;
        readonly Action<string> ride;
        readonly Func<DateTime> now;
        readonly Func<int, Task> sleep;
        readonly HashSet<long> handled = new HashSet<long>();
        volatile bool stopped;
        /// <summary>the update asked about and not answered yet: down during a ride, back with the menu</summary>
        ToastModel offered;

        /// <summary>`ride(slug)`: go to that resort (App reloads into it); `sleep` and `now` are for tests</summary>
        public ReleaseToasts(PackLibrary lib, IToastView view, ISaveStore store, Func<string> current, Action<string> ride, Func<DateTime> now = null, Func<int, Task> sleep = null)
        {
            this.lib = lib; this.view = view; this.store = store; this.current = current; this.ride = ride;
            this.now = now ?? (() => DateTime.UtcNow);
            this.sleep = sleep ?? Task.Delay;
        }

        /// <summary>a pack was installed (the picker, if open, lists it again)</summary>
        public event Action<string> Installed;

        /// <summary>the scene is going: no more toasts, catalog retries or rides (App cancels the downloads)</summary>
        public void Stop() => stopped = true;

        public List<string> Announced()
        {
            try { return Json.Parse(store.getItem(ANNOUNCED_KEY) ?? "[]") is List<object> a ? a.Select(x => x is double d ? ((long)d).ToString() : x as string).Where(x => x != null).ToList() : new List<string>(); }
            catch (FormatException) { return new List<string>(); }
        }

        void Remember(string key)
        {
            var next = Announced().Where(x => x != key).Append(key).ToList();
            store.setItem(ANNOUNCED_KEY, JsonText.Arr(next.Skip(Math.Max(0, next.Count - ANNOUNCED_MAX)).Select(JsonText.Quote)));
        }

        /// <summary>the toast that ends a story: not announced again</summary>
        void Say(string key, ToastModel m) { Remember(key); view.Put(m); }

        static string Deleted(string local) => local == "copy" ? "The copy is deleted (the MapPacker build is not touched)." : "Your local build is deleted.";

        /// <summary>the builds the watcher saw change</summary>
        public void Changed(IEnumerable<BuildChange> changes)
        {
            foreach (var change in changes)
            {
                BuildInfo b = change.Build, prev = change.Prev;
                if (!b.IsDone || handled.Contains(b.RunId)) continue;
                // seen finished already (its why or PR changed): nothing new to say
                if (prev != null && prev.State == b.State) continue;
                // first sight of a build that ended before the game started: only a recent one
                if (prev == null && (b.Ended == null || now() - b.Ended.Value.UtcDateTime > RECENT)) continue;
                string id = b.RunId.ToString();
                if (Announced().Contains(id)) continue;
                handled.Add(b.RunId);
                string name = ResortBuilds.SlugName(b.Slug);
                var m = new ToastModel { id = id, linkHref = b.LinkHref, linkText = b.LinkText };
                if (b.State == BuildState.Failed) { m.kind = ToastKind.failed; m.title = $"{name}: the build failed"; m.detail = b.Label; Say(id, m); }
                else if (b.State == BuildState.NoChange) { m.kind = ToastKind.noChange; m.title = $"{name}: no change"; m.detail = "The build finished with nothing new to publish."; Say(id, m); }
                else if (b.Slug == current()) _ = Published(b, m, name);
                else _ = Download(id, b.Slug, b.LinkHref, b.LinkText, false, false);
            }
        }

        /// <summary>a build of the resort being ridden: <see cref="Offer"/>, or its own ask while the catalog does not list it yet</summary>
        async Task Published(BuildInfo b, ToastModel m, string name)
        {
            await lib.ReadCatalog();
            if (stopped) return;
            if (Newer() != null) { Remember(m.id); Offer(); return; }
            m.kind = ToastKind.update; m.title = $"A new {name} is published"; m.detail = "Download it, then ride it (the resort reloads).";
            m.actionLabel = "Download and ride"; m.action = () => _ = Download(m.id, b.Slug, b.LinkHref, b.LinkText, true, false);
            Say(m.id, m);
        }

        /// <summary>a ride starts or the menu is back: an update of the resort waits for the menu, and so does the ask</summary>
        public void Riding(bool on)
        {
            lib.riding = on ? current() : null;
            if (offered == null) { Offer(); return; }
            if (on) view.Drop(offered.id);
            else view.Put(offered);
        }

        /// <summary>the newer release of the resort being ridden, in the last catalog read, or null</summary>
        CatalogEntry Newer() => lib.catalog != null && lib.Local().TryGetValue(current() ?? "", out var l)
            ? ResortRows.UpdateFor(l, lib.catalog, lib.formats) : null;

        static string VersionKey(CatalogEntry e) => $"{e.slug}@v{e.pack.version}";

        /// <summary>on the menu, ask once per version about a newer release of the resort being ridden</summary>
        void Offer()
        {
            if (stopped || lib.riding != null || !(Newer() is { } e) || Announced().Contains(VersionKey(e))) return;
            if (offered != null) view.Drop(offered.id);
            offered = new ToastModel
            {
                id = VersionKey(e), kind = ToastKind.update, title = $"{e.name} v{e.pack.version} is out",
                detail = $"You are on v{lib.Local()[e.slug].version}. "
                    + $"Get the new one ({ResortRows.Mb(e.pack.bytes)}) and the resort reloads.",
                actionLabel = "Download and ride", action = Update, altLabel = "Later", alt = () => offered = null,
            };
            Say(offered.id, offered);
        }

        /// <summary>download the newer release of the resort being ridden, then reload into it (the toast, or Change resort)</summary>
        public void Update()
        {
            if (!(Newer() is { } e)) return;
            offered = null;
            _ = Download(VersionKey(e), e.slug, null, null, true, false);
        }

        /// <summary>
        /// at start: Replace or Keep mine for each pack built or copied in here that is older than the published one
        /// (BUG-175), then <see cref="Offer"/>
        /// </summary>
        public async Task CheckStale()
        {
            var cat = await lib.ReadCatalog();
            if (cat == null || stopped) return;
            var local = lib.Local();
            foreach (var e in cat.resorts.Concat(cat.test).Where(x => x.pack != null))
            {
                if (!local.TryGetValue(e.slug, out var l)) continue;
                string key = $"{e.slug}@{e.pack.build}", note = ResortRows.StaleNote(l, e, lib.formats, l.name);
                if (note == "" || Announced().Contains(key)) continue;
                bool here = e.slug == current();
                Say(key, new ToastModel
                {
                    id = key, kind = ToastKind.local, title = $"A newer {l.name} is published", detail = $"{note}. Replace it? {Deleted(l.copy ? "copy" : "built")}",
                    actionLabel = "Replace", action = () => _ = Download(key, e.slug, null, null, here, true),
                    altLabel = "Keep mine", alt = () => { },
                });
            }
            Offer();
        }

        /// <summary>download and follow it, asking the catalog again while it does not list the release yet</summary>
        async Task<PackJob> Fetch(string slug, bool replace, Action<string> progress)
        {
            for (int attempt = 0; ; attempt++)
            {
                var j = lib.Download(slug, replace);
                while (j.running)
                {
                    await sleep(JOB_POLL_MS);
                    if (j.running) progress(j.Line());
                }
                await j.task;
                if (j.phase != "error" || !j.waitCatalog || attempt >= CATALOG_RETRIES) return j;
                progress("Waiting for the catalog...");
                await sleep(CATALOG_RETRY_MS);
                if (stopped) return j;
            }
        }

        async Task Download(string id, string slug, string href, string text, bool thenRide, bool replace)
        {
            string name = ResortBuilds.SlugName(slug);
            void busy(string d) => view.Put(new ToastModel { id = id, kind = ToastKind.downloading, title = thenRide ? $"Getting the new {name}" : $"{name} is published", detail = d, linkHref = href, linkText = text });
            busy("Downloading...");
            var j = await Fetch(slug, replace, busy);
            var cat = lib.catalog;
            var entries = cat?.Of(slug) ?? new List<CatalogEntry>();
            lib.Local().TryGetValue(slug, out var local);
            name = local?.name ?? entries.FirstOrDefault()?.name ?? name;
            var formats = lib.formats;
            var ok = Catalog.Newest(entries, formats);
            if (stopped || j.phase == "cancelled") { view.Drop(id); return; }
            var m = new ToastModel { id = id, linkHref = href, linkText = text };
            if (j.local != null)
            {
                string pub = ok != null ? $"the published v{ok.pack.version}" : "the published pack";
                m.kind = ToastKind.local; m.title = ok != null ? $"{name} v{ok.pack.version} is published" : $"{name} is published";
                m.detail = $"You have a {name} pack {(j.local == "copy" ? "copied in from a MapPacker build" : "built on this PC")}. Replace it with {pub}? {Deleted(j.local)}";
                m.actionLabel = "Replace"; m.action = () => _ = Download(id, slug, href, text, thenRide, true);
                m.altLabel = "Keep mine"; m.alt = () => { };
                Say(id, m);
                return;
            }
            int? f = j.phase == "done" && local != null ? local.formatVersion : (ok ?? entries.FirstOrDefault())?.pack.formatVersion;
            if (f != null && !formats.Reads(f.Value))
            {
                m.kind = ToastKind.blocked; m.title = $"{name} was published";
                string needs = f > formats.Newest ? "It needs a newer game" : "It needs rebuild";
                m.detail = $"{needs}: the pack is format {f}, this game reads {formats}.";
                Say(id, m);
                return;
            }
            if (j.phase == "error") { m.kind = ToastKind.failed; m.title = $"{name}: the download failed"; m.detail = j.error; Say(id, m); return; }
            Installed?.Invoke(slug);
            if (thenRide) { Remember(id); view.Drop(id); ride(slug); return; }
            m.kind = ToastKind.ready; m.title = $"{name} is ready";
            m.preview = local?.status == "preview" || (local?.status == null && entries.Any(e => e.status == "preview"));
            m.actionLabel = "Ride"; m.action = () => ride(slug);
            Say(id, m);
        }
    }
}
