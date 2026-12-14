using System;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// Tracks in the snow as real grooves: <see cref="TrackLayer"/> decides where each section goes and its shape, in pack
    /// metres, and each <see cref="TrackLane"/> draws its sections as a ribbon mesh in Unity space and stamps the
    /// deformation target (SnowDeform). Sections sit on the snow as drawn. The physics does not ride the tracks, in TS or here.
    /// </summary>
    public sealed class SnowTracks : IDisposable
    {
        /// <summary>m: the groomer's groove, and the deepest trench in bottomless powder</summary>
        public const double Depth = TrackLayer.Depth, MaxDepth = TrackLayer.MaxDepth;
        /// <summary>how many times faster tracks fill in while it snows: clear 1, flurries 2, storm 5</summary>
        public float fillRate = 1;
        /// <summary>the deformation window the lanes stamp into, and their stamp material (other drawn-only dents use both)</summary>
        public SnowDeform Deform => deform;
        public Material StampMaterial => stampMaterial;

        readonly TrackLayer layer;
        readonly Material material, stampMaterial;
        readonly Transform parent;
        readonly SnowDeform deform;
        TrackLane[] lanes = Array.Empty<TrackLane>();
        readonly TrackLane[] bootLanes;
        readonly Func<float, float, float> surface;

        /// <param name="deform">the deformation target the lanes stamp (null: none)</param>
        public SnowTracks(DemGround ground, Material material, Material stampMaterial, SnowDeform deform, Transform parent = null)
        {
            this.material = material; this.stampMaterial = stampMaterial; this.parent = parent; this.deform = deform;
            var snow = new TrackGround(ground);
            layer = new TrackLayer(snow);
            surface = (x, z) => { var o = WorldFrame.Origin; return (float)(snow.Height(x + o.x, z + o.y) - o.z); };
            bootLanes = new[] { NewLane("boot skid tracks"), NewLane("boot skid tracks") };
            SetDiscipline(Discipline.Board);
        }

        TrackLane NewLane(string name)
        {
            var l = new TrackLane(name, material, stampMaterial, surface, parent);
            deform?.sources.Add(l);
            return l;
        }

        void DropLane(TrackLane l)
        {
            deform?.sources.Remove(l);
            l.Dispose();
        }

        public void SetDiscipline(Discipline d)
        {
            if (!layer.SetDiscipline(d)) return;
            foreach (var l in lanes) DropLane(l);
            lanes = new TrackLane[layer.LaneCount];
            for (int i = 0; i < lanes.Length; i++) lanes[i] = NewLane("board tracks");
            SnowDeform.MarkDirty();
        }

        /// <summary>
        /// Per frame, on the render pose (TS RideFrame.syncView: rider.applyRenderPose() first, restoreSimPose() after).
        /// `riding` = on a chair or gondola (no track). Uploads the changed vertices at the end.
        /// </summary>
        public void Update(Rider r, float dt, bool riding)
        {
            foreach (var l in lanes) l.Tick(dt * fillRate);
            foreach (var l in bootLanes) l.Tick(dt * fillRate);
            layer.BootSkid(r, bootLanes);
            layer.Lay(r, riding, lanes);
            foreach (var l in lanes) l.Flush();
            foreach (var l in bootLanes) l.Flush();
        }

        /// <summary>sections laid in every lane (board, ski and boot grooves)</summary>
        public int Sections => lanes.Sum(l => l.Count) + bootLanes.Sum(l => l.Count);

        /// <summary>every lane emptied: the snow as before the first track (a time trial's ghost run starts on it)</summary>
        public void Clear()
        {
            foreach (var l in lanes) l.Clear();
            foreach (var l in bootLanes) l.Clear();
            layer.Clear();
        }

        public void Dispose()
        {
            foreach (var l in lanes) DropLane(l);
            foreach (var l in bootLanes) DropLane(l);
            lanes = Array.Empty<TrackLane>();
        }
    }
}
