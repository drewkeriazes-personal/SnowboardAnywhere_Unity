using System.Collections.Generic;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>
    /// FEAT-443 (U-54): the piste overlay, TS RunsOverlay.ts. Every run's centre line 0.6 m above the higher of its own z
    /// and the drawn terrain, in its difficulty colour, one draw call of line segments (RunLines.shader: 0.85 opacity,
    /// FEAT-054's depth pull). Hidden until <see cref="Toggle"/> (the P key while riding; the mountain view shows it).
    /// It is its own mesh, not a terrain shader input: the terrain shader (U-42) needs nothing for it.
    /// </summary>
    public sealed class RunsOverlay : MonoBehaviour
    {
        public const double Lift = 0.6;
        static readonly Dictionary<string, int> COLORS = new Dictionary<string, int>
        {
            ["novice"] = 0x22c55e, ["easy"] = 0x22c55e, ["intermediate"] = 0x3b82f6, ["advanced"] = 0x111111,
            ["expert"] = 0x111111, ["extreme"] = 0xf97316, ["freeride"] = 0xf97316,
        };

        public TerrainLod terrain;
        [Tooltip("RunLines.shader (a reference keeps it in a player build); empty: found by name")]
        public Shader shader;
        Drape lines;
        MeshRenderer view;

        public bool Visible => view != null && view.enabled;

        public void Init(TerrainLod terrain)
        {
            this.terrain = terrain;
            var x = new List<double>(); var y = new List<double>(); var z = new List<double>();
            var col = new List<Color>(); var idx = new List<int>();
            foreach (var run in terrain.Pack.Features.Runs)
            {
                if (run.Points.Length < 2) continue;
                var c = Tint(run.Difficulty ?? "intermediate");
                for (int i = 1; i < run.Points.Length; i++)
                    foreach (var p in new[] { run.Points[i - 1], run.Points[i] })
                    {
                        idx.Add(x.Count);
                        x.Add(p[0]); y.Add(p[1]); z.Add(p.Length > 2 ? p[2] : double.NaN); col.Add(c);
                    }
            }
            lines = new Drape(x, y, z, col, idx, MeshTopology.Lines, Lift, true, false);
            var go = new GameObject("runs", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = lines.mesh;
            view = go.GetComponent<MeshRenderer>();
            view.sharedMaterial = new Material(shader != null ? shader : Shader.Find("SnowboardAnywhere/RunLines")) { name = "Run lines" };
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.enabled = false;
            transform.position = Drape.Anchor;
        }

        static Color Tint(string difficulty)
        {
            int h = COLORS.TryGetValue(difficulty, out var v) ? v : 0x888888;
            return new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f).linear;
        }

        public void Toggle() => view.enabled = !view.enabled;

        void LateUpdate() { if (lines != null) Tick(); }

        /// <summary>after the terrain's Tick: follow the frame origin and re-drape where the LOD changed (only while shown)</summary>
        public void Tick()
        {
            transform.position = Drape.Anchor;
            if (view.enabled) lines.Update(terrain, null);
        }
    }
}
