using System;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-47 (FEAT-217): snow off the trees the rider brushes or hits. Each LateUpdate (after the ride's Update) it reads
    /// <see cref="Ride"/> (U-29's RideDriver), runs <see cref="TreeBrush"/> over the near trees <see cref="trees"/> streams
    /// (<see cref="TreeCrowns"/>) at that renderer's snow of the day, sends the particles to <see cref="Puffs"/> (U-50's spray)
    /// and the shaken trees nearest the rider to TreeNear's _TreeShed, which draws them bare where the snow fell until they
    /// build back over TreeBrush.RECOVER_S. Hook up from code, with U-50's (#109) Spray:
    /// <c>shed.Ride = driver; shed.Puffs = TreeSnowShed.Unity(spray.Emit, spray.Commit);</c>. The rider's trail
    /// (<see cref="BoughTrail"/>) and the trees he set shivering (<see cref="TreeShakes"/>) go to the same shader (TreeNudge.hlsl).
    /// </summary>
    public sealed class TreeSnowShed : MonoBehaviour, IPuffSink
    {
        public TreeRenderer trees;
        /// <summary>the ride whose rider shakes the trees; null: nothing brushes, the trees still build back</summary>
        public ITreeSnowRide Ride;
        /// <summary>where the snow goes (pack metres); null drops it (the shader still shows the shed)</summary>
        public IPuffSink Puffs;

        public TreeBrush Brush { get; private set; }
        /// <summary>the trees that let go of their snow by themselves (<see cref="Unload"/>), over the same brush</summary>
        public TreeUnload Unloads { get; private set; }
        /// <summary>how hard a puff started in the last step (0..1), for the thump (TS audio.treePuff)</summary>
        public double Thump { get; private set; }

        /// <summary>how deep the rider is in a crown (0: in none .. 1), for the boughs' sound</summary>
        public double Touching => Brush?.Touched?.Overlap ?? 0;

        TreeStream stream;
        TreeCrowns crowns;
        readonly TreeSnowDay day = new TreeSnowDay();
        readonly Vector4[] shed = new Vector4[2 * TreeBrush.ShedMax];
        readonly BoughTrail trail = new BoughTrail();
        readonly TreeShakes shakes = new TreeShakes();
        static readonly Vector4[] nudge = new Vector4[2 * BoughTrail.Max], shake = new Vector4[2 * TreeShakes.Max];
        static readonly int ShedId = Shader.PropertyToID("_TreeShed"), ShedNId = Shader.PropertyToID("_TreeShedN");
        static readonly int NudgeId = Shader.PropertyToID("_TreeNudge"), NudgeNId = Shader.PropertyToID("_TreeNudgeN");
        static readonly int ShakeId = Shader.PropertyToID("_TreeShake"), ShakeNId = Shader.PropertyToID("_TreeShakeN");

        void LateUpdate()
        {
            using var mark = FrameMarks.Of("tree snow");
            // the rider even when it can't brush (TS RideFrame): the shaken trees shown are the ones nearest it
            if (Ride == null) Step(new BrushRider { LastHit = "" }, Time.deltaTime, false);
            else Step(Ride.Brush, Time.deltaTime, Ride.Brushing);
        }

        /// <summary>one frame of dt s with the rider at r (pack); active false only runs the regrowth clock</summary>
        public double Step(in BrushRider r, double dt, bool active = true, bool live = true)
        {
            if (trees == null || trees.Stream == null) return Thump = 0;
            if (stream != trees.Stream)
            {
                stream = trees.Stream;
                crowns = new TreeCrowns(stream.Cells, trees.Pack.Meta.Instances);
                Brush = new TreeBrush(crowns, this, day);
                Unloads = new TreeUnload(crowns, Brush);
            }
            (day.Load, day.Storm, day.Keep) = (trees.snowLoad, trees.snowStorm, trees.snowKeep);
            (day.Melt, day.Ghost) = (trees.snowMelt, trees.snowGhost);
            (day.GhostLo, day.GhostHi) = trees.GhostBand;
            Thump = Brush.Update(r, dt, active, live);
            for (int i = 0; i < Brush.ShownCount; i++)
            {
                var s = Brush.Shown[i];
                var p = WorldFrame.ToUnity(s.X, s.Y, 0);
                shed[2 * i] = new Vector4(p.x, p.z, (float)s.Gone, (float)s.At);
                shed[2 * i + 1] = new Vector4((float)s.Dx, (float)s.Dy, (float)s.All, (float)s.Top);
            }
            Shader.SetGlobalVectorArray(ShedId, shed);
            Shader.SetGlobalFloat(ShedNId, Brush.ShownCount);
            trail.Step(r, dt, active);
            shakes.Step(r, dt, active, Brush.Touched, crowns);
            Show(trail);
            Show(shakes);
            return Thump;
        }

        /// <summary>the trail to the near trees' shader, which swings the boughs it brushed</summary>
        public static void Show(BoughTrail trail)
        {
            for (int i = 0; i < trail.Count; i++)
            {
                var t = trail[i];
                Vector3 at = WorldFrame.ToUnity(t.X, t.Y, t.Z), way = WorldFrame.Dir(t.DirX, t.DirY, 0);
                nudge[2 * i] = new Vector4(at.x, at.y, at.z, (float)t.Age);
                nudge[2 * i + 1] = new Vector4(way.x, way.z, (float)t.Push, 0);
            }
            Shader.SetGlobalVectorArray(NudgeId, nudge);
            Shader.SetGlobalFloat(NudgeNId, trail.Count);
        }

        /// <summary>the shivering trees to the near trees' shader</summary>
        public static void Show(TreeShakes shakes)
        {
            for (int i = 0; i < shakes.Count; i++)
            {
                var s = shakes[i];
                Vector3 at = WorldFrame.ToUnity(s.X, s.Y, s.At), way = WorldFrame.Dir(s.DirX, s.DirY, 0);
                shake[2 * i] = new Vector4(at.x, at.z, (float)s.Time, (float)s.Amp);
                shake[2 * i + 1] = new Vector4(way.x, way.z, at.y, (float)s.All);
            }
            Shader.SetGlobalVectorArray(ShakeId, shake);
            Shader.SetGlobalFloat(ShakeNId, shakes.Count);
        }

        /// <summary>
        /// after this frame's <see cref="Step"/>: a tree near the rider letting go of its snow, if one does (none before the trees
        /// stream)
        /// </summary>
        public bool Unload(in TreeUnload.Frame f, out TreeUnload.Event e)
        {
            e = default;
            return Unloads != null && Unloads.Step(f, out e);
        }

        /// <summary>a sink for an emitter in the Unity frame (U-50's Spray.Emit and Commit: position, velocity, life, size, kind)</summary>
        public static IPuffSink Unity(Action<Vector3, Vector3, float, float, float> emit, Action commit) => new UnitySink { emit = emit, commit = commit };

        sealed class UnitySink : IPuffSink
        {
            public Action<Vector3, Vector3, float, float, float> emit;
            public Action commit;
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) =>
                emit(WorldFrame.ToUnity(x, y, z), WorldFrame.Dir(vx, vy, vz), (float)life, (float)size, kind);
            public void Commit() => commit();
        }

        void OnDisable()
        {
            Shader.SetGlobalFloat(ShedNId, 0);
            Shader.SetGlobalFloat(NudgeNId, 0);
            Shader.SetGlobalFloat(ShakeNId, 0);
        }

        void IPuffSink.Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) => Puffs?.Emit(x, y, z, vx, vy, vz, life, size, kind);
        void IPuffSink.Commit() => Puffs?.Commit();
    }
}
