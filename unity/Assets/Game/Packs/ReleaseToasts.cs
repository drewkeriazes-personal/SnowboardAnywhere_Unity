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

    /// <summary>a finished maintainer build, as U-75's build watch will report it (TS BuildChange: the build and its previous state)</summary>
    public sealed class BuildDone
    {
        public long runId;
        /// <summary>published, no-change or failed</summary>
        public string slug, state, label, linkHref, linkText;
        /// <summary>the state the watcher saw before; null at first sight</summary>
        public string prevState;
        public DateTime? doneAt;
    }

    /// <summary>
    /// FEAT-457 (U-74): TS ui/ReleaseToast.ts. When a maintainer's build is published the pack downloads on its own and a
    /// toast says it is ready, with Ride; the resort being ridden is not swapped under the game, its toast offers Download
    /// and ride. A pack in another format says needs rebuild or a newer game, with no Ride. A No change or Failed build gets
    /// a toast too. BUG-140: a pack this game did not install is never replaced on its own: Replace or Keep mine. BUG-175
    /// (<see cref="CheckStale"/>): once at start, a pack built or copied in here that is older than the published one gets
    /// the same choice, once per published build. Announced ids are kept in the save store (`releaseToasts`), so a
    /// restart does not say a story again. The builds come from U-75's watcher (<see cref="Changed"/>); until then only
    /// the stale check runs.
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

        /// <summary>`ride(slug)`: go to that resort (App reloads into it); `sleep` and `now` are for tests</summary>
        public ReleaseToasts(PackLibrary lib, IToastView view, ISaveStore store, Func<string> current, Action<string> ride, Func<DateTime> now = null, Func<int, Task> sleep = null)
        {
            this.lib = lib; this.view = view; this.store = store; this.current = current; this.ride = ride;
            this.now = now ?? (() => DateTime.UtcNow);
            this.sleep = sleep ?? Task.Delay;
        }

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

        static string SlugName(string slug) => string.Join(" ", slug.Split('-').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)));
        static string Deleted(string local) => local == "copy" ? "The copy is deleted (the MapPacker build is not touched)." : "Your local build is deleted.";

        /// <summary>the builds the watcher saw change (U-75)</summary>
        public void Changed(IEnumerable<BuildDone> changes)
        {
            foreach (var b in changes)
            {
                if (!(b.state == "published" || b.state == "no-change" || b.state == "failed") || handled.Contains(b.runId)) continue;
                if (b.prevState == b.state) continue;
                // first sight of a build that ended before the game started: only a recent one
                if (b.prevState == null && (b.doneAt == null || now() - b.doneAt.Value > RECENT)) continue;
                string id = b.runId.ToString();
                if (Announced().Contains(id)) continue;
                handled.Add(b.runId);
                string name = SlugName(b.slug);
                var m = new ToastModel { id = id, linkHref = b.linkHref, linkText = b.linkText };
                if (b.state == "failed") { m.kind = ToastKind.failed; m.title = $"{name}: the build failed"; m.detail = b.label; Say(id, m); }
                else if (b.state == "no-change") { m.kind = ToastKind.noChange; m.title = $"{name}: no change"; m.detail = "The build finished with nothing new to publish."; Say(id, m); }
                else if (b.slug == current())
                {
                    m.kind = ToastKind.update; m.title = $"A new {name} is published"; m.detail = "Download it, then ride it (the resort reloads).";
                    m.actionLabel = "Download and ride"; m.action = () => _ = Download(id, b.slug, b.linkHref, b.linkText, true, false);
                    Say(id, m);
                }
                else _ = Download(id, b.slug, b.linkHref, b.linkText, false, false);
            }
        }

        /// <summary>BUG-175: each pack built or copied in here that is older than the published one: Replace or Keep mine</summary>
        public async Task CheckStale()
        {
            var cat = await lib.ReadCatalog();
            if (cat == null || stopped) return;
            var local = lib.Local();
            foreach (var e in cat.resorts.Concat(cat.test).Where(x => x.pack != null))
            {
                if (!local.TryGetValue(e.slug, out var l)) continue;
                string key = $"{e.slug}@{e.pack.build}", note = ResortRows.StaleNote(l, e, l.name);
                if (note == "" || Announced().Contains(key)) continue;
                bool here = e.slug == current();
                Say(key, new ToastModel
                {
                    id = key, kind = ToastKind.local, title = $"A newer {l.name} is published", detail = $"{note}. Replace it? {Deleted(l.copy ? "copy" : "built")}",
                    actionLabel = "Replace", action = () => _ = Download(key, e.slug, null, null, here, true),
                    altLabel = "Keep mine", alt = () => { },
                });
            }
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
            string name = SlugName(slug);
            void busy(string d) => view.Put(new ToastModel { id = id, kind = ToastKind.downloading, title = thenRide ? $"Getting the new {name}" : $"{name} is published", detail = d, linkHref = href, linkText = text });
            busy("Downloading...");
            var j = await Fetch(slug, replace, busy);
            var cat = lib.catalog;
            var entries = cat == null ? new List<CatalogEntry>() : cat.resorts.Concat(cat.test).Where(e => e.slug == slug && e.pack != null).ToList();
            lib.Local().TryGetValue(slug, out var local);
            name = local?.name ?? entries.FirstOrDefault()?.name ?? name;
            var ok = entries.FirstOrDefault(e => e.pack.formatVersion == Catalog.Format);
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
            int? f = j.phase == "done" && local != null ? local.formatVersion : ok != null ? Catalog.Format : entries.FirstOrDefault()?.pack.formatVersion;
            if (f != null && f != Catalog.Format)
            {
                m.kind = ToastKind.blocked; m.title = $"{name} was published";
                m.detail = f > Catalog.Format ? $"It needs a newer game: the pack is format {f}, this game reads {Catalog.Format}." : $"It needs rebuild: the pack is format {f}, this game reads {Catalog.Format}.";
                Say(id, m);
                return;
            }
            if (j.phase == "error") { m.kind = ToastKind.failed; m.title = $"{name}: the download failed"; m.detail = j.error; Say(id, m); return; }
            if (thenRide) { Remember(id); view.Drop(id); ride(slug); return; }
            m.kind = ToastKind.ready; m.title = $"{name} is ready";
            m.preview = local?.status == "preview" || (local?.status == null && entries.Any(e => e.status == "preview"));
            m.actionLabel = "Ride"; m.action = () => ride(slug);
            Say(id, m);
        }
    }
}
