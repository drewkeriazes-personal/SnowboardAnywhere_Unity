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
    /// Every lift's towers, stations and carriers, instanced. Lifts share their pieces, so each camera gives a piece the copies it
    /// needs of all the lifts near its view, and draws it once a level: a resort's lifts cost a few dozen draws however many there
    /// are. Drawn for each game and scene camera as it starts (TreeRenderer's way), so a paused game and the edit-mode stills draw
    /// them too. A lift's pieces draw only while its ropes do, so they hide with a lift still waiting for its ground, an inactive
    /// root, or the perf ablation's forceRenderingOff.
    /// </summary>
    public sealed class LiftCarriers : IDisposable
    {
        sealed class Line
        {
            /// <summary>the carrier, and the glass over it (null: none)</summary>
            public BuiltInstances carrier, glass;
            /// <summary>the towers and stations: a piece and where its copies stand (object to world)</summary>
            public List<(BuiltInstances piece, List<Matrix4x4> stands)> standing = new List<(BuiltInstances, List<Matrix4x4>)>();
            public Renderer ropes;
            public Bounds bounds;
            public LiftRuntime lift;
            /// <summary>where the carriers are along it (null: none)</summary>
            public LiftSpans spans;
            /// <summary>how a carrier on the rope from station a to b is turned, and one on the rope back</summary>
            public Matrix4x4 toB, toA;
            public int hidden = -1;
        }

        readonly GameObject root;
        readonly List<Line> lines = new List<Line>();
        /// <summary>every piece the lifts have, each once</summary>
        readonly List<BuiltInstances> pieces = new List<BuiltInstances>();
        readonly BuiltView view = new BuiltView();
        SeenCarrier[] seen = new SeenCarrier[256];
        readonly Plane[] planes = new Plane[6];
        bool subscribed;

        /// <summary>the carriers' clock (s): where <see cref="LiftRuntime.CarrierAt"/> puts them now</summary>
        public double Time;

        /// <param name="root">the lifts' root: its layer is the draws', and its destruction ends them</param>
        public LiftCarriers(GameObject root)
        {
            this.root = root;
            RenderPipelineManager.beginCameraRendering += OnCamera;
            subscribed = true;
        }

        /// <summary>
        /// Lift i draws its carriers and what stands along it while <paramref name="ropes"/> is drawn, inside
        /// <paramref name="bounds"/> (world), in place of what it drew before. <paramref name="carrier"/> null: it has none
        /// </summary>
        public void Set(int i, LiftRuntime lift, Renderer ropes, Bounds bounds,
            List<(BuiltInstances piece, List<Matrix4x4> stands)> standing, BuiltInstances carrier, BuiltInstances glass = null)
        {
            while (lines.Count <= i) lines.Add(new Line());
            var l = lines[i];
            (l.lift, l.ropes, l.bounds, l.standing, l.carrier, l.glass) = (lift, ropes, bounds, standing, carrier, glass);
            l.spans = carrier != null ? new LiftSpans(lift) : null;
            if (carrier != null) (l.toB, l.toA) = (Matrix4x4.Rotate(Facing(lift, 1)), Matrix4x4.Rotate(Facing(lift, -1)));
            l.hidden = -1;
            foreach (var p in standing.Select(s => s.piece).Append(carrier).Append(glass))
                if (p != null && !pieces.Contains(p)) pieces.Add(p);
        }

        /// <summary>
        /// how a carrier on rope `side` is turned: each faces its rope's travel, as a detachable chair turns round the bull wheel.
        /// The models' front is three.js +z (Unity -z), so the rope from station a to b turns them by the line's yaw plus a half turn
        /// </summary>
        public static Quaternion Facing(LiftRuntime l, int side) =>
            Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0) * (side > 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity);

        /// <summary>how many towers and stations stand along lift i (0 for a carpet)</summary>
        public int Stands(int i) => i < lines.Count ? lines[i].standing.Sum(m => m.stands.Count) : 0;

        /// <summary>lift i's carrier left out of the draw (the rider's own chair is drawn there), or -1</summary>
        public int Hidden(int i) => i < lines.Count ? lines[i].hidden : -1;

        public void Hide(int i, int carrier) => lines[i].hidden = carrier;

        public Bounds BoundsOf(int i) => lines[i].bounds;

        /// <summary>whether lift i's carriers draw now: it has some and its ropes are drawn</summary>
        public bool Drawn(int i) => i < lines.Count && lines[i].spans != null && Drawn(lines[i]);

        static bool Drawn(Line l) =>
            l.ropes != null && l.ropes.enabled && !l.ropes.forceRenderingOff && l.ropes.gameObject.activeInHierarchy;

        /// <summary>
        /// Every copy this camera needs into its piece, and the box round their lifts: those in its view, and those within
        /// `shadows` m of it, which can throw a shadow into it from outside. Returns how many, a fading one counted twice
        /// </summary>
        public int Gather(Camera cam, float shadows, out Bounds box)
        {
            foreach (var p in pieces) p.Clear();
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            var eye = cam.transform.position;
            view.Look(new Float3(eye.x, eye.y, eye.z), Math.Tan(cam.fieldOfView * Math.PI / 360), shadows,
                cam.orthographic ? cam.orthographicSize : 0);
            for (int i = 0; i < 6; i++)
                view.Side(i, new Float3(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z), planes[i].distance);
            box = default;
            bool any = false;
            foreach (var l in lines)
            {
                if (!Drawn(l) || (l.bounds.SqrDistance(eye) > shadows * shadows && !GeometryUtility.TestPlanesAABB(planes, l.bounds)))
                    continue;
                if (any) box.Encapsulate(l.bounds); else box = l.bounds;
                any = true;
                foreach (var (piece, stands) in l.standing)
                    for (int i = 0; i < stands.Count; i++)
                    {
                        var at = stands[i];
                        int levels = view.Levels(at.m03, at.m13, at.m23, piece.Reach);
                        if (levels != 0) piece.Add(levels, at, at.m03, at.m13, at.m23);
                    }
                if (l.spans == null) continue;
                int n = l.spans.See(view, Time, l.hidden, l.carrier.Reach, ref seen);
                for (int i = 0; i < n; i++)
                {
                    ref var c = ref seen[i];
                    ref var turned = ref c.Side > 0 ? ref l.toB : ref l.toA;
                    l.carrier.Add(c.Levels, turned, c.X, c.Y, c.Z);
                    l.glass?.Add(c.Levels, turned, c.X, c.Y, c.Z);
                }
            }
            int copies = 0;
            foreach (var p in pieces) copies += p.Count;
            return copies;
        }

        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("lifts: draw");
            if (root == null) { Dispose(); return; } // destroyed without a Dispose (the stills never call one)
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float shadows = urp != null && urp.supportsMainLightShadows ? urp.shadowDistance : 0;
            if (Gather(cam, shadows, out var box) == 0) return;
            // a MeshRenderer's defaults: take shadows, ambient from the probes
            var rp = new RenderParams(BuiltLook.Material)
            {
                camera = cam, layer = root.layer, worldBounds = box, receiveShadows = true,
                lightProbeUsage = LightProbeUsage.BlendProbes, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes,
            };
            foreach (var p in pieces)
            {
                p.ShadowReach = shadows;
                rp.shadowCastingMode = p.Material == null ? ShadowCastingMode.On : ShadowCastingMode.Off; // glass throws none
                p.Draw(rp, view);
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
