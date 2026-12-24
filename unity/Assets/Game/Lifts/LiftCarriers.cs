using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// Every lift's towers, stations and carriers, instanced. Lifts share their pieces, so each camera gathers one list a
    /// piece from all the lifts near its view and draws it once a level: a resort's lifts cost a few dozen draws however many
    /// there are. Drawn for each game and scene camera as it starts (TreeRenderer's way), so a paused game and the edit-mode
    /// stills draw them too. A lift's pieces draw only while its ropes do, so they hide with a lift still waiting for its
    /// ground, an inactive root, or the perf ablation's forceRenderingOff.
    /// </summary>
    public sealed class LiftCarriers : IDisposable
    {
        /// <summary>instances per draw: the default instance data is the object-to-world and world-to-object matrices</summary>
        public const int MaxPerDraw = 511;

        sealed class Line
        {
            /// <summary>the carrier, and the glass over it (null: none)</summary>
            public BuiltInstances carrier, glass;
            /// <summary>the towers and stations: a piece and where its copies stand (object to world)</summary>
            public List<(BuiltInstances piece, List<Matrix4x4> stands)> standing = new List<(BuiltInstances, List<Matrix4x4>)>();
            public Renderer ropes;
            public Bounds bounds;
            public Matrix4x4[] poses = Array.Empty<Matrix4x4>();
            public int hidden = -1;
        }

        readonly GameObject root;
        readonly List<Line> lines = new List<Line>();
        /// <summary>this camera's copies of each piece; the lists are kept, so a frame makes no garbage</summary>
        readonly Dictionary<BuiltInstances, List<Matrix4x4>> gathered = new Dictionary<BuiltInstances, List<Matrix4x4>>();
        readonly Plane[] planes = new Plane[6];
        bool subscribed;

        /// <param name="root">the lifts' root: its layer is the draws', and its destruction ends them</param>
        public LiftCarriers(GameObject root)
        {
            this.root = root;
            RenderPipelineManager.beginCameraRendering += OnCamera;
            subscribed = true;
        }

        /// <summary>
        /// Lift i draws <paramref name="count"/> carriers and what stands along it while <paramref name="ropes"/> is drawn,
        /// inside <paramref name="bounds"/> (world), in place of what it drew before. The poses keep their values when the
        /// count is unchanged.
        /// </summary>
        public void Set(int i, Renderer ropes, Bounds bounds, List<(BuiltInstances piece, List<Matrix4x4> stands)> standing,
            BuiltInstances carrier, int count, BuiltInstances glass = null)
        {
            while (lines.Count <= i) lines.Add(new Line());
            var l = lines[i];
            (l.ropes, l.bounds, l.standing, l.carrier, l.glass) = (ropes, bounds, standing, carrier, glass);
            if (l.poses.Length != count) l.poses = new Matrix4x4[count];
            l.hidden = -1;
        }

        /// <summary>how many towers and stations stand along lift i (0 for a carpet)</summary>
        public int Stands(int i) => i < lines.Count ? lines[i].standing.Sum(m => m.stands.Count) : 0;

        /// <summary>lift i's carrier poses (object to world), in carrier order, to write; empty with no carriers</summary>
        public Matrix4x4[] Poses(int i) => i < lines.Count ? lines[i].poses : Array.Empty<Matrix4x4>();

        /// <summary>lift i's carrier left out of the draw (the rider's own chair is drawn there), or -1</summary>
        public int Hidden(int i) => i < lines.Count ? lines[i].hidden : -1;

        public void Hide(int i, int carrier) => lines[i].hidden = carrier;

        public Bounds BoundsOf(int i) => lines[i].bounds;

        /// <summary>whether lift i's carriers draw now: it has some and its ropes are drawn</summary>
        public bool Drawn(int i) => i < lines.Count && lines[i].poses.Length > 0 && Drawn(lines[i]);

        static bool Drawn(Line l) =>
            l.ropes != null && l.ropes.enabled && !l.ropes.forceRenderingOff && l.ropes.gameObject.activeInHierarchy;

        /// <summary>
        /// Every copy of each piece this camera needs, and the box round their lifts: those in its view, and those within
        /// `shadows` m of it, which can throw a shadow into it from outside. The lists are the next call's to reuse.
        /// </summary>
        public IReadOnlyDictionary<BuiltInstances, List<Matrix4x4>> Gather(Camera cam, float shadows, out Bounds box)
        {
            foreach (var g in gathered.Values) g.Clear();
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            var eye = cam.transform.position;
            box = default;
            bool any = false;
            foreach (var l in lines)
            {
                if (!Drawn(l) || (l.bounds.SqrDistance(eye) > shadows * shadows && !GeometryUtility.TestPlanesAABB(planes, l.bounds)))
                    continue;
                if (any) box.Encapsulate(l.bounds); else box = l.bounds;
                any = true;
                foreach (var (piece, stands) in l.standing) Copies(piece).AddRange(stands);
                if (l.carrier != null) Riding(Copies(l.carrier), l);
                if (l.glass != null) Riding(Copies(l.glass), l);
            }
            return gathered;

            List<Matrix4x4> Copies(BuiltInstances piece)
            {
                if (!gathered.TryGetValue(piece, out var list)) gathered[piece] = list = new List<Matrix4x4>();
                return list;
            }

            static void Riding(List<Matrix4x4> into, Line l)
            {
                for (int k = 0; k < l.poses.Length; k++) if (k != l.hidden) into.Add(l.poses[k]);
            }
        }

        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("lifts: draw");
            if (root == null) { Dispose(); return; } // destroyed without a Dispose (the stills never call one)
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float shadows = urp != null && urp.supportsMainLightShadows ? urp.shadowDistance : 0;
            Gather(cam, shadows, out var box);
            // a MeshRenderer's defaults: take shadows, ambient from the probes
            var rp = new RenderParams(BuiltLook.Material)
            {
                camera = cam, layer = root.layer, worldBounds = box, receiveShadows = true,
                lightProbeUsage = LightProbeUsage.BlendProbes, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes,
            };
            foreach (var pair in gathered)
            {
                if (pair.Value.Count == 0) continue;
                pair.Key.ShadowReach = shadows;
                rp.shadowCastingMode = pair.Key.Material == null ? ShadowCastingMode.On : ShadowCastingMode.Off; // glass throws none
                pair.Key.Draw(rp, pair.Value);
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
