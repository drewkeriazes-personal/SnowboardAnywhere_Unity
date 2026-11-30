using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: the time trial start and finish gates (the sign half of TS world/TrialWorld.ts) for the courses of U-27's
    /// <see cref="Courses"/>. Starts (and finishes) within CLUSTER m of each other share one larger sign listing every
    /// course on its own row, so gates never stack; the nearest MAX_GATES within GATE_RANGE stand while trials are on.
    /// A gate is two poles and a banner across the course, facing up it. Not colliders, as in TS.
    /// </summary>
    public sealed class TrialGates
    {
        const double CLUSTER = 30, GATE_RANGE = 900;
        const int MAX_GATES = 10;
        static readonly Dictionary<string, string> DIFF_COLOR = new Dictionary<string, string>
        {
            ["novice"] = "#22c55e", ["easy"] = "#22c55e", ["intermediate"] = "#2563eb", ["advanced"] = "#111111", ["expert"] = "#111111", ["extreme"] = "#f97316", ["freeride"] = "#f97316",
        };

        public sealed class Cluster { public string kind; public double x, y; public double[] dir; public List<Course> courses = new List<Course>(); }

        public readonly GameObject root = new GameObject("time trial gates");
        public readonly List<Cluster> clusters = new List<Cluster>();
        /// <summary>the standing gates by cluster index</summary>
        public readonly Dictionary<int, GameObject> gates = new Dictionary<int, GameObject>();
        readonly IPropGround ground;
        readonly Material pole = PropMaterial.Lit("gate pole", "#dddddd", 0.5f, 0.4f);
        bool enabled;

        public TrialGates(List<Course> courses, IPropGround ground)
        {
            this.ground = ground;
            foreach (var c in courses)
            {
                int n = c.points.Length;
                double fx = c.points[n - 1][0] - c.points[n - 2][0], fy = c.points[n - 1][1] - c.points[n - 2][1], fl = Js.hypot(fx, fy);
                if (fl == 0) fl = 1;
                foreach (var (kind, p, dir) in new[] { ("start", c.start, c.dir), ("finish", c.finish, new[] { fx / fl, fy / fl }) })
                {
                    var hit = clusters.FirstOrDefault(k => k.kind == kind && Js.hypot(k.x - p[0], k.y - p[1]) < CLUSTER);
                    if (hit != null)
                    {
                        hit.courses.Add(c);
                        int m = hit.courses.Count;
                        hit.x = (hit.x * (m - 1) + p[0]) / m; hit.y = (hit.y * (m - 1) + p[1]) / m;
                    }
                    else clusters.Add(new Cluster { kind = kind, x = p[0], y = p[1], dir = new[] { dir[0], dir[1] }, courses = { c } });
                }
            }
        }

        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (!value) { foreach (var g in gates.Values) DestroyNow(g); gates.Clear(); }
            }
        }

        /// <summary>keep signs for the nearest start and finish clusters round (x, y), pack metres</summary>
        public void UpdateGates(double x, double y)
        {
            if (!enabled) return;
            var near = clusters.Select((k, i) => (i, k, d: Js.hypot(k.x - x, k.y - y))).Where(e => e.d < GATE_RANGE)
                .OrderBy(e => e.d).Take(MAX_GATES).ToList(); // OrderBy is stable, as Array.prototype.sort
            var keep = new HashSet<int>(near.Select(e => e.i));
            foreach (int id in gates.Keys.Where(id => !keep.Contains(id)).ToList()) { DestroyNow(gates[id]); gates.Remove(id); }
            foreach (var (i, k, _) in near)
                if (!gates.ContainsKey(i) && !double.IsNaN(ground.Height(k.x, k.y))) gates[i] = BuildSign(k); // none on ground not yet loaded
        }

        static void DestroyNow(GameObject g) { if (Application.isPlaying) UnityEngine.Object.Destroy(g); else UnityEngine.Object.DestroyImmediate(g); }

        /// <summary>the sign texture's height for its rows (TS signTexture's canvas height)</summary>
        public static int SignHeight(int rows, bool more, bool single) => single ? 140 : 120 + 84 * rows + (more ? 60 : 0) + 16;

        GameObject BuildSign(Cluster k)
        {
            var gate = new GameObject($"{k.kind} gate");
            gate.transform.SetParent(root.transform, false);
            gate.transform.localPosition = WorldFrame.ToUnity(k.x, k.y, ground.Height(k.x, k.y));
            gate.transform.localRotation = Quaternion.Euler(0, (float)(Math.Atan2(k.dir[0], k.dir[1]) * 180 / Math.PI), 0); // local x across the course, the sign faces up it
            var rows = k.courses.Take(6).ToList();
            int more = k.courses.Count - rows.Count;
            bool single = k.courses.Count == 1;
            var tex = SignTexture(k.kind == "start" ? "START" : "FINISH", rows, more, single);
            float W = single ? 8 : 9, H = (float)tex.height / tex.width * W, bottom = k.kind == "finish" ? 3.2f : 2.4f, half = W / 2;
            var poleMesh = Geo.Cylinder(0.08f, 0.1f, bottom + H, 8).ToMesh("gate pole");
            foreach (int sx in new[] { -1, 1 })
                PropMaterial.Part(gate.transform, "gate pole", poleMesh, true, pole).transform.localPosition = new Vector3(sx * half, (bottom + H) / 2, 0);
            var face = PropMaterial.Lit("gate face", "#ffffff", 0.75f, 0, tex);
            // three's box groups: four edge faces in the pole material, both broad faces lettered
            PropMaterial.Part(gate.transform, "gate banner", Geo.Box(W + 0.3f, H, 0.06f).ToMesh("gate banner", 5), true, pole, pole, pole, pole, face)
                .transform.localPosition = new Vector3(0, bottom + H / 2, 0);
            return gate;
        }

        static string Diff(string d) => DIFF_COLOR.TryGetValue(d ?? "intermediate", out var c) ? c : "#2563eb";

        /// <summary>a header and one row per course, sized to the number of rows, readable at a distance</summary>
        static Texture2D SignTexture(string label, List<Course> rows, int more, bool single)
        {
            const int W = 1024, HEAD = 120, ROW = 84;
            var g = new Canvas2D(W, SignHeight(rows.Count, more > 0, single));
            var f = Canvas2D.Family("Segoe UI", "Helvetica Neue", "Arial");
            Color32 white = Canvas2D.Hex("#ffffff");
            if (single)
            {
                g.FillRect(0, 0, W, g.H, Canvas2D.Hex(Diff(rows[0].difficulty)));
                g.Text(f, 72, FontStyle.Bold, label, 32, 72, white, "left", "middle");
                g.Text(f, 52, FontStyle.Normal, Clip(rows[0].name, 22), W - 32, 74, white, "right", "middle");
            }
            else
            {
                g.FillRect(0, 0, W, g.H, Canvas2D.Hex("#111827"));
                g.FillRect(0, 0, W, HEAD, Canvas2D.Hex("#facc15"));
                g.Text(f, 80, FontStyle.Bold, label, 32, HEAD / 2 + 4, Canvas2D.Hex("#111111"), "left", "middle");
                for (int i = 0; i < rows.Count; i++)
                {
                    float y = HEAD + ROW * i + ROW / 2 + 8;
                    g.FillRect(32, y - 26, 52, 52, Canvas2D.Hex(Diff(rows[i].difficulty)));
                    g.StrokeRect(32, y - 26, 52, 52, 3, white);
                    g.Text(f, 56, FontStyle.Normal, Clip(rows[i].name, 26), 108, y + 2, white, "left", "middle");
                }
                if (more > 0) g.Text(f, 44, FontStyle.Italic, $"+{more} more", 108, HEAD + ROW * rows.Count + 38, Canvas2D.Hex("#cbd5e1"), "left", "middle");
            }
            return g.ToTexture("gate sign", 4);
        }

        static string Clip(string s, int n) => s == null ? "" : s.Length > n ? s.Substring(0, n) : s;
    }
}
