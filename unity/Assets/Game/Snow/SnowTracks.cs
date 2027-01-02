using System;
using System.Collections.Generic;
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
        /// <summary>how many times faster tracks fill in while it snows: clear 1, flurries 2, storm 5</summary>
        public float fillRate = 1;
        /// <summary>the deformation window the lanes stamp into, and their stamp material (other drawn-only dents use both)</summary>
        public SnowDeform Deform => deform;
        public Material StampMaterial => stampMaterial;

        static readonly int BoardId = Shader.PropertyToID("_TrackBoard"), BoardHalfId = Shader.PropertyToID("_TrackBoardHalf");
        /// <summary>half the length and width (m) of what he stands on: the longest and widest board, or both skis</summary>
        static readonly Vector4 BoardHalf = new Vector4(0.8f, 0.155f), SkisHalf = new Vector4(0.85f, 0.185f);

        readonly TrackLayer layer;
        readonly Material material, stampMaterial;
        readonly Transform parent;
        readonly SnowDeform deform;
        TrackLane[] lanes = Array.Empty<TrackLane>();
        readonly TrackLane[] bootLanes;
        /// <summary>the other riders' two shared lanes and their layer, made on their first tracks</summary>
        TrackLane[] crowdLanes = Array.Empty<TrackLane>();
        CrowdTracks crowd;
        readonly TrackGround snow;
        readonly Func<float, float, float> surface;

        /// <param name="deform">the deformation target the lanes stamp (null: none)</param>
        public SnowTracks(DemGround ground, Material material, Material stampMaterial, SnowDeform deform, Transform parent = null)
        {
            this.material = material; this.stampMaterial = stampMaterial; this.parent = parent; this.deform = deform;
            snow = new TrackGround(ground);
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
            SetBoard(r);
            layer.BootSkid(r, bootLanes);
            layer.Lay(r, riding, lanes);
            foreach (var l in lanes) l.Flush();
            foreach (var l in bootLanes) l.Flush();
            foreach (var l in crowdLanes)
            {
                l.Tick(dt * fillRate);
                l.Flush();
            }
        }

        /// <summary>where the player's board is, so that the track under it is not drawn over the deck (SnowCut.hlsl)</summary>
        public static void SetBoard(Rider r)
        {
            var at = WorldFrame.ToUnity(r.X, r.Y, r.Z);
            Shader.SetGlobalVector(BoardId, new Vector4(at.x, at.z, (float)Math.Sin(r.Heading), (float)Math.Cos(r.Heading)));
            bool on = !r.Unstrapped && r.Crashed <= 0;
            Shader.SetGlobalVector(BoardHalfId, !on ? Vector4.zero : r.Discipline == Discipline.Ski ? SkisHalf : BoardHalf);
        }

        /// <summary>the ride recording's clock (s): the player's sections laid from here on carry it</summary>
        public double Now { set { foreach (var l in Own) l.Now = value; } }

        /// <summary>
        /// the player's own tracks as they were at `time` on the recording's clock, so a replayed rider cuts his line and does not
        /// follow it; infinity: all of them. The other riders' stay
        /// </summary>
        public void ShowAt(double time)
        {
            foreach (var l in Own) l.ShowAt(time);
        }

        /// <summary>he rewound to `time`: what he cut after it is gone</summary>
        public void Undo(double time)
        {
            foreach (var l in Own) l.Undo(time);
        }

        IEnumerable<TrackLane> Own => lanes.Concat(bootLanes);

        /// <summary>the other riders' tracks this frame, round the player at (px, py) (pack metres); uploaded by the next Update</summary>
        public void LayCrowd(IReadOnlyList<CrowdTrackWriter> riders, double px, double py)
        {
            if (crowd == null)
            {
                if (riders.Count == 0) return;
                crowdLanes = new[] { NewLane("crowd tracks"), NewLane("crowd tracks") };
                crowd = new CrowdTracks(snow, crowdLanes[0], crowdLanes[1]);
            }
            crowd.Lay(riders, px, py);
        }

        /// <summary>sections laid in every lane (board, ski and boot grooves)</summary>
        public int Sections => lanes.Sum(l => l.Count) + bootLanes.Sum(l => l.Count) + crowdLanes.Sum(l => l.Count);

        /// <summary>every lane emptied: the snow as before the first track (a time trial's ghost run starts on it)</summary>
        public void Clear()
        {
            foreach (var l in lanes) l.Clear();
            foreach (var l in bootLanes) l.Clear();
            foreach (var l in crowdLanes) l.Clear();
            crowd?.Clear();
            layer.Clear();
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(BoardHalfId, Vector4.zero);
            foreach (var l in lanes) DropLane(l);
            foreach (var l in bootLanes) DropLane(l);
            foreach (var l in crowdLanes) DropLane(l);
            lanes = Array.Empty<TrackLane>();
            crowdLanes = Array.Empty<TrackLane>();
        }
    }
}
