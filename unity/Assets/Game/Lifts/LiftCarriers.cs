using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using UnityEngine.Rendering;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// Each lift's carriers drawn as one instanced mesh, as TS Lifts.ts draws its InstancedMesh: one draw per lift and pass
    /// rather than a GameObject per chair, which at Vail was most of a view's draw calls. Drawn for each game and scene
    /// camera as it starts (TreeRenderer's way), so a paused game and the edit-mode stills draw them too. A lift's carriers
    /// draw only while its towers do, so they hide with a lift still waiting for its ground, an inactive root, or the perf
    /// ablation's forceRenderingOff.
    /// </summary>
    public sealed class LiftCarriers : IDisposable
    {
        /// <summary>instances per draw: the default instance data is the object-to-world and world-to-object matrices</summary>
        public const int MaxPerDraw = 511;

        sealed class Line
        {
            public Mesh mesh, glass;
            /// <summary>the carriers in real materials (null: the plain ones), and the towers with where each height's stand</summary>
            public BuiltInstances chairs;
            public IReadOnlyList<(BuiltInstances mast, List<Matrix4x4> stands)> masts;
            public Renderer towers;
            public Bounds bounds;
            public Matrix4x4[] poses;
            public int hidden = -1;
        }

        readonly GameObject root;
        readonly Material material, glass;
        readonly List<Line> lines = new List<Line>();
        readonly List<(int start, int count)> runs = new List<(int, int)>();
        bool subscribed;

        /// <param name="root">the lifts' root: its layer is the draws', and its destruction ends them</param>
        /// <param name="material">the lifts' lit material, GPU instancing on (Resources/LiftLit.mat, so a player has its variants)</param>
        /// <param name="glass">the cabins' see-through glass, GPU instancing on (Resources/CabinGlass.mat)</param>
        public LiftCarriers(GameObject root, Material material, Material glass)
        {
            this.root = root;
            this.material = material;
            this.glass = glass;
            material.enableInstancing = true;
            glass.enableInstancing = true;
            RenderPipelineManager.beginCameraRendering += OnCamera;
            subscribed = true;
        }

        /// <summary>
        /// Lift i draws <paramref name="count"/> carriers of <paramref name="mesh"/> while <paramref name="towers"/> is
        /// drawn, inside <paramref name="bounds"/> (world); count 0: none (a carpet). <paramref name="glass"/>: a mesh drawn
        /// see-through at each carrier too (a cabin's windows). The poses keep their values when the count is unchanged.
        /// </summary>
        public void Set(int i, Mesh mesh, int count, Renderer towers, Bounds bounds, Mesh glass = null)
        {
            while (lines.Count <= i) lines.Add(new Line());
            var l = lines[i];
            l.mesh = count > 0 ? mesh : null;
            l.glass = glass;
            (l.chairs, l.masts) = (null, null);
            l.towers = towers;
            l.bounds = bounds;
            if (l.poses == null || l.poses.Length != count) l.poses = new Matrix4x4[count];
            l.hidden = -1;
        }

        /// <summary>
        /// lift i's chairs and towers drawn in real materials from now until its next <see cref="Set"/>: `masts` is a tower
        /// of each height and where they stand (object to world)
        /// </summary>
        public void Dress(int i, BuiltInstances chairs, IReadOnlyList<(BuiltInstances mast, List<Matrix4x4> stands)> masts)
        {
            (lines[i].chairs, lines[i].masts) = (chairs, masts);
        }

        /// <summary>lift i's towers drawn in real materials (0 for a plain lift)</summary>
        public int Stands(int i) => i < lines.Count && lines[i].masts != null ? lines[i].masts.Sum(m => m.stands.Count) : 0;

        /// <summary>lift i's carrier poses (object to world), in carrier order, to write; empty with no carriers</summary>
        public Matrix4x4[] Poses(int i) => i < lines.Count ? lines[i].poses : Array.Empty<Matrix4x4>();

        /// <summary>lift i's carrier left out of the draw (the rider's own chair is drawn there), or -1</summary>
        public int Hidden(int i) => i < lines.Count ? lines[i].hidden : -1;

        public void Hide(int i, int carrier) => lines[i].hidden = carrier;

        public Bounds BoundsOf(int i) => lines[i].bounds;

        /// <summary>whether lift i's carriers draw now: it has some and its towers are drawn</summary>
        public bool Drawn(int i) => i < lines.Count && Drawn(lines[i]);

        static bool Drawn(Line l) =>
            l.mesh != null && l.towers != null && l.towers.enabled && !l.towers.forceRenderingOff && l.towers.gameObject.activeInHierarchy;

        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("lifts: draw");
            if (root == null) { Dispose(); return; } // destroyed without a Dispose (the stills never call one)
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            foreach (var l in lines)
            {
                if (!Drawn(l)) continue;
                // a MeshRenderer's defaults, as the carriers had: cast and take shadows, ambient and reflections from the probes
                var rp = new RenderParams(material)
                {
                    camera = cam, layer = root.layer, worldBounds = l.bounds, shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true, lightProbeUsage = LightProbeUsage.BlendProbes,
                    reflectionProbeUsage = ReflectionProbeUsage.BlendProbes,
                };
                if (l.masts != null) foreach (var (mast, stands) in l.masts) mast.Draw(rp, stands);
                if (l.chairs != null) { l.chairs.Draw(rp, l.poses, l.hidden); continue; }
                LiftNetwork.CarrierRuns(l.poses.Length, l.hidden, MaxPerDraw, runs);
                foreach (var (start, count) in runs) Graphics.RenderMeshInstanced(rp, l.mesh, 0, l.poses, count, start);
                if (l.glass == null) continue;
                rp.material = glass;
                rp.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var (start, count) in runs) Graphics.RenderMeshInstanced(rp, l.glass, 0, l.poses, count, start);
            }
        }

        public void Dispose()
        {
            if (!subscribed) return;
            RenderPipelineManager.beginCameraRendering -= OnCamera;
            subscribed = false;
        }
    }
}
