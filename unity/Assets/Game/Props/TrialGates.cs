using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The time trial start and finish signs (the sign half of TS world/TrialWorld.ts), where <see cref="TrialSigns"/>
    /// lays them out: each start at its line, a shared start's listing sign with a sub-gate per course, and nearby finishes
    /// on one sign. The nearest MAX_GATES places within GATE_RANGE stand while trials are on. A sign is two poles and a
    /// banner across the course, facing up it. Not colliders, as in TS.
    /// </summary>
    public sealed class TrialGates
    {
        const double GATE_RANGE = 900;
        const int MAX_GATES = 10;
        static readonly Dictionary<string, string> DIFF_COLOR = new Dictionary<string, string>
        {
            ["novice"] = "#22c55e", ["easy"] = "#22c55e", ["intermediate"] = "#2563eb", ["advanced"] = "#111111", ["expert"] = "#111111", ["extreme"] = "#f97316", ["freeride"] = "#f97316",
        };

        public readonly GameObject root = new GameObject("time trial gates");
        public readonly List<SignPlace> clusters;
        /// <summary>the standing places by index in <see cref="clusters"/>, each sign a child</summary>
        public readonly Dictionary<int, GameObject> gates = new Dictionary<int, GameObject>();
        readonly IPropGround ground;
        /// <summary>the banner's edges; the poles are in the built surfaces' shared material</summary>
        readonly Material pole = PropMaterial.Lit("gate pole", "#dddddd", 0.5f, 0.4f);
        static readonly Coat Steel = Coat.Of(Surface.Galvanized, "#c6c8ca");
        readonly List<(int i, double d)> near = new List<(int, double)>(); // UpdateGates' buffers, kept between frames
        readonly List<int> drop = new List<int>();
        // nearest first, ties by index: stable, as Array.prototype.sort
        static readonly Comparison<(int i, double d)> ByDistance = (a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.i.CompareTo(b.i);
        bool enabled;

        public TrialGates(List<Course> courses, IPropGround ground)
        {
            this.ground = ground;
            clusters = TrialSigns.Layout(courses);
        }

        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (!value) { foreach (var g in gates.Values) Drop(g); gates.Clear(); }
            }
        }

        /// <summary>keep signs for the nearest start and finish clusters round (x, y), pack metres</summary>
        public void UpdateGates(double x, double y)
        {
            if (!enabled) return;
            near.Clear();
            for (int i = 0; i < clusters.Count; i++)
            {
                double d = Geom2D.Length(clusters[i].X - x, clusters[i].Y - y);
                if (d < GATE_RANGE) near.Add((i, d));
            }
            near.Sort(ByDistance);
            if (near.Count > MAX_GATES) near.RemoveRange(MAX_GATES, near.Count - MAX_GATES);
            drop.Clear();
            foreach (int id in gates.Keys) if (!Keeps(id)) drop.Add(id);
            foreach (int id in drop) { Drop(gates[id]); gates.Remove(id); }
            foreach (var (i, _) in near)
            {
                var k = clusters[i];
                // none on ground not yet loaded
                if (!gates.ContainsKey(i) && k.Signs.All(g => !double.IsNaN(ground.Height(g.X, g.Y)))) gates[i] = BuildPlace(k);
            }
        }

        bool Keeps(int id) { foreach (var e in near) if (e.i == id) return true; return false; }

        /// <summary>a gate with the meshes, sign material and texture BuildSign made for it (the pole and built materials are shared)</summary>
        void Drop(GameObject g)
        {
            var owned = new HashSet<UnityEngine.Object>();
            foreach (var f in g.GetComponentsInChildren<MeshFilter>()) owned.Add(f.sharedMesh);
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != pole && m != BuiltLook.Material) { owned.Add(m); var t = m.GetTexture("_BaseMap"); if (t != null) owned.Add(t); }
            foreach (var o in owned) PropMaterial.Destroy(o);
            PropMaterial.Destroy(g);
        }

        /// <summary>the sign texture's height for its rows (TS signTexture's canvas height)</summary>
        public static int SignHeight(int rows, bool more, bool single) => single ? 140 : 120 + 84 * rows + (more ? 60 : 0) + 16;

        GameObject BuildPlace(SignPlace k)
        {
            string kind = k.Kind == SignKind.Start ? "start" : "finish";
            var place = new GameObject($"{kind} gate");
            place.transform.SetParent(root.transform, false);
            foreach (var s in k.Signs) BuildSign(s, kind).transform.SetParent(place.transform, false);
            return place;
        }

        GameObject BuildSign(TrialSign k, string kind)
        {
            var gate = new GameObject($"{kind} sign");
            gate.transform.localPosition = WorldFrame.ToUnity(k.X, k.Y, ground.Height(k.X, k.Y));
            // local x across the course, the sign faces up it
            gate.transform.localRotation = Quaternion.Euler(0, (float)(Math.Atan2(k.DirX, k.DirY) * 180 / Math.PI), 0);
            var rows = k.Courses.Take(6).ToList();
            int more = k.Courses.Count - rows.Count;
            bool single = k.Courses.Count == 1;
            var tex = SignTexture(k.Kind == SignKind.Start ? "START" : "FINISH", rows, more, single);
            float W = (float)k.Width, H = (float)tex.height / tex.width * W, bottom = k.Kind == SignKind.Finish ? 3.2f : 2.4f, half = W / 2;
            double tall = bottom + H;
            var turned = new BuiltMesh();
            turned.Turned(new Float3(0, (float)(-tall / 2), 0), Float3.Up, new[] { (0, 0), (0.1, 0), (0.08, tall), (0, tall) }, 16, Steel);
            var poleMesh = BuiltLook.ToMesh(turned, "gate pole");
            foreach (int sx in new[] { -1, 1 })
                PropMaterial.Part(gate.transform, "gate pole", poleMesh, true, BuiltLook.Material).transform.localPosition = new Vector3(sx * half, (bottom + H) / 2, 0);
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
