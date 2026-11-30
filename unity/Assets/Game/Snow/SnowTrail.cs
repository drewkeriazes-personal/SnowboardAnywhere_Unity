using SnowboardAnywhere.Game.Ride;
using UnityEngine;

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

        void LateUpdate()
        {
            var s = driver != null ? driver.session : null;
            if (s == null) return;
            if (tracks == null)
            {
                deform = new SnowDeform();
                tracks = new SnowTracks(s.ground, new Material(tracksShader), new Material(stampShader), deform, transform);
                if (printsShader != null && printStampShader != null) prints = new BootTrail(s.ground, printsShader, printStampShader, deform, transform);
            }
            deform.enabled = snowDents;
            Frame(tracks, deform, s.sim, Time.deltaTime, prints);
        }

        /// <summary>one frame after the physics: lanes on the render pose, then the window on the sim pose</summary>
        public static void Frame(SnowTracks tracks, SnowDeform deform, Sim.Rider r, float dt, BootTrail prints = null)
        {
            r.applyRenderPose();
            try { tracks.Update(r, dt, false); prints?.Update(r, dt, tracks.fillRate); }
            finally { r.restoreSimPose(); }
            deform.Update(r.x, r.y, r.vx, r.vy);
        }

        void OnDestroy()
        {
            tracks?.Dispose();
            prints?.Dispose();
            deform?.Dispose();
        }
    }
}
