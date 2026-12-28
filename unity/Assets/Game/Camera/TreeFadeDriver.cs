using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// FEAT-449 (U-60): TS world/TreeFade.ts's per-frame update, FEAT-155's see-through trees. It moves the run the trees'
    /// vertex function (Trees/Shaders/TreeFade.hlsl, U-45) tests against: from the rider to a look-ahead point 10 to 30 m
    /// out along the smoothed travel direction, plus a slower point that keeps the old line faded for a moment after a
    /// turn, and the board's path over the next half second (a tree within about 1 m of it, the one about to be hit,
    /// stays solid). The strength eases in and out over 0.3 s with `on`. Space is Unity's through <see cref="WorldFrame"/>:
    /// TS three.js (x, y, -z) is Unity (x, y, z), which the vertex function's distances do not see.
    /// </summary>
    public sealed class TreeFade
    {
        /// <summary>look-ahead distance: LOOK_MIN m, plus LOOK_PER_MS m per m/s of speed, up to LOOK_MAX</summary>
        const double LOOK_MIN = 10, LOOK_MAX = 30, LOOK_PER_MS = 1;
        /// <summary>the board's path over the next KEEP_T s (the shader keeps trees near it solid)</summary>
        const double KEEP_T = 0.5;
        /// <summary>time constants (s): the look-ahead point, the slow one, the travel direction; the ease in and out</summary>
        const double TAU = 0.4, TAU_SLOW = 1.5, TAU_DIR = 0.6, SWITCH_S = 0.3;

        static readonly int RiderId = Shader.PropertyToID("_TreeFadeRider"), NextId = Shader.PropertyToID("_TreeFadeNext"),
            AheadId = Shader.PropertyToID("_TreeFadeAhead"), AheadSlowId = Shader.PropertyToID("_TreeFadeAheadSlow"), KId = Shader.PropertyToID("_TreeFadeK");

        /// <summary>0..1: how much the fade applies; Unity world points the shader reads</summary>
        public float k;
        public Vector3 rider, next, ahead, aheadSlow;
        double dirX, dirY = 1;
        bool aheadSet;

        /// <summary>
        /// One frame (TS TreeFade.update): the rider at the sim pose in pack metres and m/s, `groundHeight` the snow under
        /// the look-ahead point (pack x, y), `on` the setting and a third-person camera. Sets the shader globals.
        /// </summary>
        public void Update(Camera cam, double x, double y, double z, double vx, double vy, Func<double, double, double> groundHeight, float dt, bool on)
        {
            dt = Mathf.Max(0, dt);
            k = Mathf.Clamp01(k + (on ? 1 : -1) * dt / (float)SWITCH_S);
            if (k == 0) aheadSet = false;
            else Move(cam, x, y, z, vx, vy, groundHeight, dt);
            Shader.SetGlobalFloat(KId, k);
            Shader.SetGlobalVector(RiderId, rider);
            Shader.SetGlobalVector(NextId, next);
            Shader.SetGlobalVector(AheadId, ahead);
            Shader.SetGlobalVector(AheadSlowId, aheadSlow);
        }

        /// <summary>
        /// the fade as a ride leaves it on the frame the rider of a chase view (<see cref="EyePose.chase"/>) reaches the spot, for
        /// its still: <see cref="ChaseStill"/>'s run-in, so the look-ahead points trail as they do at that speed
        /// </summary>
        public void Arrive(Camera cam, IGround ground, EyePose view)
        {
            double speed = view.chase ?? throw new ArgumentException($"view {view.id} is not a chase view");
            foreach (var (x, y, z, vx, vy) in ChaseStill.RunIn(ground, view.x, view.y, view.h, speed))
                Update(cam, x, y, z, vx, vy, (px, py) => ground.groundHeight(px, py), ChaseStill.Dt, true);
        }

        void Move(Camera cam, double x, double y, double z, double vx, double vy, Func<double, double, double> groundHeight, double dt)
        {
            rider = WorldFrame.ToUnity(x, y, z + 1);
            next = WorldFrame.ToUnity(x + vx * KEEP_T, y + vy * KEEP_T, z + 1);
            // along the travel direction, smoothed so linked turns do not sweep it (where the camera looks when nearly stopped)
            double sp = Math.Sqrt(vx * vx + vy * vy), wx, wy;
            if (sp > 1.5) { wx = vx / sp; wy = vy / sp; }
            else
            {
                var (fx, fy, _) = WorldFrame.DirToPack(cam.transform.forward);
                double l = Math.Sqrt(fx * fx + fy * fy);
                if (l == 0) l = 1;
                wx = fx / l; wy = fy / l;
            }
            if (!aheadSet) { dirX = wx; dirY = wy; }
            else { double kd = 1 - Math.Exp(-dt / TAU_DIR); dirX += (wx - dirX) * kd; dirY += (wy - dirY) * kd; }
            double dl = Math.Sqrt(dirX * dirX + dirY * dirY);
            if (dl == 0) dl = 1;
            double d = Math.Min(LOOK_MAX, LOOK_MIN + LOOK_PER_MS * sp), ax = x + dirX / dl * d, ay = y + dirY / dl * d;
            double gz = groundHeight(ax, ay);
            var want = WorldFrame.ToUnity(ax, ay, (double.IsNaN(gz) || double.IsInfinity(gz) ? z : gz) + 1);
            if (!aheadSet || Vector3.Distance(want, ahead) > 40) { ahead = aheadSlow = want; aheadSet = true; }
            else
            {
                ahead = Vector3.Lerp(ahead, want, (float)(1 - Math.Exp(-dt / TAU)));
                aheadSlow = Vector3.Lerp(aheadSlow, want, (float)(1 - Math.Exp(-dt / TAU_SLOW)));
            }
        }

        /// <summary>nothing fades (the globals' K at 0)</summary>
        public static void Off() => Shader.SetGlobalFloat(KId, 0);
    }

    /// <summary>
    /// FEAT-449 (U-60): runs <see cref="TreeFade"/> each frame after the ride camera (TS RideFrame step 10): on in the
    /// third-person cameras with the See-through trees setting, off in first person, the helmet cam and free fly. Put it
    /// beside the <see cref="RideCamera"/>.
    /// </summary>
    [RequireComponent(typeof(RideCamera)), DefaultExecutionOrder(100)]
    public sealed class TreeFadeDriver : MonoBehaviour
    {
        [Tooltip("TS settings.seeThroughTrees (on by default)")]
        public bool seeThroughTrees = true;
        public readonly TreeFade fade = new TreeFade();
        RideCamera rideCamera;

        void OnEnable() => rideCamera = GetComponent<RideCamera>();

        void OnDisable() => TreeFade.Off();

        void LateUpdate()
        {
            var rig = rideCamera.Rig;
            if (rig == null || !(rideCamera.Target is ICameraTarget t)) return;
            var r = t.Rider;
            fade.Update(rig.camera, r.X, r.Y, r.Z, r.Vx, r.Vy, t.GroundHeight, Time.deltaTime, seeThroughTrees && !rig.Detached && !rig.FirstPerson);
        }
    }
}
