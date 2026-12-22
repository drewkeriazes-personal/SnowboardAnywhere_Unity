using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>How the mountain view draws a mark's label: its text, colour (0xRRGGBB), size in px and weight.</summary>
    public readonly struct MarkStyle
    {
        public MarkStyle(string text, int color, float size, bool bold)
        {
            Text = text; Color = color; Size = size; Bold = bold;
        }

        public string Text { get; }
        public int Color { get; }
        public float Size { get; }
        public bool Bold { get; }
    }

    /// <summary>
    /// The map's words: the help lines, the line under the cursor on the 2D map, the picked zone's line in the mountain
    /// view and its marks' labels. Port of the text in game/src/ui/ResortMap.ts and MountainView.ts. Every number goes
    /// through <see cref="Units.F"/> (JS toFixed), so the lines read the same on a German PC as in TS. Names are UI Toolkit
    /// rich text inside &lt;noparse&gt;, where TS escaped them for HTML.
    /// </summary>
    public static class MapText
    {
        const string Dot = " · ";
        const double FeetPerMetre = 3.28084;
        /// <summary>a run's name shows on the 2D map within this many metres of the cursor</summary>
        const double NearRunMetres = 60;

        /// <summary>the 2D map's help: the pad's once it is in use, else the mouse's; both show the zoom</summary>
        /// <param name="parks">the resort has terrain parks, which P or R1 L1 frame</param>
        public static string Help(bool pad, double zoom, bool parks = false) => pad
            ? $"L stick move · R2 L2 zoom ({Units.F(zoom, 1)}x) · Cross drop in{(parks ? " · R1 L1 parks" : "")}"
                + " · Triangle 3D mountain view · Circle close"
            : $"click to drop in · scroll to zoom ({Units.F(zoom, 1)}x) · drag to pan{(parks ? " · P go to park" : "")}"
                + " · Home resets · V 3D mountain view · M or Esc to close";

        /// <summary>
        /// the park feature under the cursor: a jump's size, a jib's length and profile, a pipe's name and walls, then its
        /// line and park ("Large jump · Upper · Golden Peak Terrain Park")
        /// </summary>
        public static string ParkMark(ParkMark m, bool metric)
        {
            string what = m.Kind switch
            {
                ParkMarkKind.Jump => $"{m.Size} jump",
                ParkMarkKind.Pipe => (m.Pipe.Name ?? "Halfpipe") + (m.Pipe.Wall is double w ? $", {Length(w, metric)} walls" : ""),
                _ => $"{Length(m.Feature.Length, metric)} {JibWords(m.Feature.Kind)}{m.Kind.ToString().ToLowerInvariant()}",
            };
            var parts = new List<string> { what };
            if (!string.IsNullOrEmpty(m.LineName) && m.LineName != m.ParkName) parts.Add(m.LineName);
            if (!string.IsNullOrEmpty(m.ParkName)) parts.Add(m.ParkName);
            return HudText.Raw(string.Join(Dot, parts));
        }

        /// <summary>metres to one decimal, or whole feet</summary>
        static string Length(double metres, bool metric) =>
            metric ? $"{Units.F(metres, metres % 1 == 0 ? 0 : 1)} m" : $"{Units.F(metres * FeetPerMetre, 0)} ft";

        /// <summary>a jib's profile as the pack writes it, with a space after; empty when not known</summary>
        static string JibWords(JibKind k) => k switch
        {
            JibKind.Flat => "flat ",
            JibKind.Down => "down ",
            JibKind.FlatDown => "flat-down ",
            JibKind.DownFlatDown => "down-flat-down ",
            JibKind.Rainbow => "rainbow ",
            JibKind.Kinked => "kinked ",
            _ => "",
        };

        /// <summary>the mountain view's help, for the pad or for the mouse and keys</summary>
        public static string MountainHelp(bool pad) => pad
            ? "L stick move · R stick turn · R2 L2 zoom · L1 R1 drop zones · Cross drop in · Triangle 2D map · Circle close"
            : "click a drop zone to drop in · drag to turn · right drag or WASD to move · scroll or Q / E to zoom"
                + " · Tab, Enter: drop zones · Home resets · V 2D map · M or Esc to close";

        /// <summary>the info line's first row: the resort's name in bold, then the help</summary>
        public static string Title(string resort, string help) => $"<b>{HudText.Raw(resort)}</b>{Dot}{help}";

        /// <summary>an altitude in whole metres or feet, as toFixed(0) (no thousands comma, unlike the HUD's)</summary>
        public static string Height(double metres, bool metric) =>
            metric ? $"{Units.F(metres, 0)} m" : $"{Units.F(metres * FeetPerMetre, 0)} ft";

        /// <summary>
        /// the 2D map's point under the cursor: pack x, y, the ground height there, and the nearest named run with its
        /// mogul score when it has one (null: no run near)
        /// </summary>
        public static string HoverLine(double x, double y, double ground, bool metric, RunFeature near)
        {
            string line = $"{Units.F(x, 0)}, {Units.F(y, 0)} m{Dot}{Height(ground, metric)}";
            if (near == null) return line;
            line += Dot + HudText.Raw(near.Name);
            if ((near.MogulScore ?? 0) > 0) line += $"{Dot}moguls {Units.F(near.MogulScore.Value, 2)}";
            return line;
        }

        /// <summary>
        /// the named run with a point nearest (x, y), within <see cref="NearRunMetres"/>; only every second point is
        /// checked, and the first run found keeps a tie
        /// </summary>
        public static RunFeature NearestRun(IEnumerable<RunFeature> runs, double x, double y)
        {
            double best = NearRunMetres;
            RunFeature run = null;
            foreach (var r in runs)
            {
                if (string.IsNullOrEmpty(r.Name) || r.Points == null) continue;
                for (int i = 0; i < r.Points.Length; i += 2)
                {
                    double dx = r.Points[i][0] - x, dy = r.Points[i][1] - y, d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < best) { best = d; run = r; }
                }
            }
            return run;
        }

        /// <summary>a time trial start flag's label on the 2D map: the course name, then its best in tenths when it has one</summary>
        public static string CourseFlag(string name, double? best) => best is double b ? $"{name} {Units.F(b, 1)}s" : name;

        /// <summary>the zone the mountain view is about: the one stepped to (Tab, L1 / R1) over the one under the cursor</summary>
        public static DropZone Subject(IReadOnlyList<DropZone> zones, int focus, DropZone hover) => focus >= 0 ? zones[focus] : hover;

        /// <summary>the mountain view's line for a zone: its name, kind, height and up to four other names there; "" for none</summary>
        public static string ZoneLine(DropZone zone, bool metric)
        {
            if (zone == null) return "";
            string also = "";
            if (zone.also.Count > 0)
            {
                also = $"{Dot}also {HudText.Raw(string.Join(", ", zone.also.Take(4)))}";
                if (zone.also.Count > 4) also += $" +{zone.also.Count - 4}";
            }
            return $"<b>{HudText.Raw(zone.name)}</b>{Dot}{Kind(zone.kind)}{Dot}{Height(zone.z, metric)}{also}";
        }

        static string Kind(DropKind kind) => kind switch
        {
            DropKind.lift => "top of the lift",
            DropKind.peak => "peak",
            DropKind.run => "top of the run",
            _ => "time trial start",
        };

        /// <summary>the mountain view's message while it flies down to a zone</summary>
        public static string Dropping(DropZone zone) => $"Dropping in at {HudText.Raw(zone.name)}...";

        /// <summary>the mountain view's message when a pick can't drop in (`why`: "during Outrun")</summary>
        public static string NoDropIns(string why) => $"No drop-ins {why}";

        /// <summary>
        /// a mark's label in the mountain view: zones and peaks add their height; the hot zone is gold, bold and largest,
        /// runs small and plain, the rest bold in their kind's colour
        /// </summary>
        public static MarkStyle Style(MountainMark mark, bool metric)
        {
            bool hot = mark.Hot;
            string text = mark.Kind == MarkKind.Zone || mark.Kind == MarkKind.Peak ? $"{mark.Name} {Height(mark.Z, metric)}" : mark.Name;
            int color = mark.Kind switch
            {
                MarkKind.Zone => hot ? 0xffe08a : 0xffffff,
                MarkKind.Peak => 0xf5dd8c,
                MarkKind.Lift => 0xffb3bd,
                MarkKind.Lodge => 0xf1d2ab,
                _ => 0xcfe0ff,
            };
            float size = hot ? 15 : mark.Kind == MarkKind.Run ? 11 : 12;
            return new MarkStyle(text, color, size, hot || mark.Kind != MarkKind.Run);
        }
    }
}
