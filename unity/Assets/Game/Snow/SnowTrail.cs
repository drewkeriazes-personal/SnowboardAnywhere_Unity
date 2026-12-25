using SnowboardAnywhere.Game.Ride;
using UnityEngine;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-438 (U-49): the tracks and the deformation on a production ride, in TS RideFrame's order: after the frame's
    /// physics, the lanes are laid on the render pose (syncView), then the window follows the rider and is captured
    /// (step 10). Runs in LateUpdate, after RideDriver's Update. Drag in the two shaders (Tracks, Hidden/.../SnowStamp).
    /// </summary>
    public sealed class SnowTrail : MonoBehaviour
    {
        public RideDriver driver;
        public Shader tracksShader, stampShader;
        [Tooltip("U-51: SnowboardAnywhere/Bootprints and Hidden/SnowboardAnywhere/PrintStamp (none: no prints)")]
        public Shader printsShader, printStampShader;
        [Tooltip("TS Snow dents setting (off on the Low preset): the soft sag round the tracks")]
        public bool snowDents = true;
        public SnowDeform deform { get; private set; }
        public SnowTracks tracks { get; private set; }
        public BootTrail prints { get; private set; }
        Material tracksMat, stampMat;

        void LateUpdate()
        {
            using var mark = FrameMarks.Of("snow trail");
            var s = driver != null ? driver.Session : null;
            if (s == null) return;
            if (tracks == null)
            {
                if (tracksShader == null || stampShader == null) { enabled = false; Debug.LogError("SnowTrail: assign tracksShader and stampShader", this); return; }
                deform = new SnowDeform();
                tracksMat = new Material(tracksShader); stampMat = new Material(stampShader);
                tracks = new SnowTracks(s.Ground, tracksMat, stampMat, deform, transform);
                if (printsShader != null && printStampShader != null) prints = new BootTrail(s.Ground, printsShader, printStampShader, deform, transform);
            }
            deform.enabled = snowDents;
            prints?.StepAlone(s.Rider, Time.deltaTime);
            Frame(tracks, deform, s.Rider, Time.deltaTime, prints);
        }

        /// <summary>one frame after the physics: lanes on the render pose, then the window on the sim pose</summary>
        public static void Frame(SnowTracks tracks, SnowDeform deform, Sim.Rider r, float dt, BootTrail prints = null, bool seated = false)
        {
            r.ApplyRenderPose();
            try { tracks.Update(r, dt, seated); prints?.Update(dt, tracks.fillRate); }
            finally { r.RestoreSimPose(); }
            deform.Update(r.X, r.Y, r.Vx, r.Vy);
        }

        void OnDestroy()
        {
            tracks?.Dispose();
            prints?.Dispose();
            deform?.Dispose();
            if (tracksMat != null) { Destroy(tracksMat); Destroy(stampMat); }
        }
    }
}
