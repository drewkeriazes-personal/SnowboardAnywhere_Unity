using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-152 (TS world/SnowCover.ts buryGate and buryShape): where the board sits in loose snow. From BURY_FROM of loose
    /// snow, all in by BURY_FULL, the board is tail low and nose up: the tail sinks with the depth, less as the board planes
    /// (TAIL_SLOW of the depth slow, TAIL_PLANED by the sim's planing speed, a few cm at high speed), and the nose floats
    /// near the surface until, slow in deep snow, the nose dig (the sim's NoseSink) takes it down to the tail and past it.
    /// On the groomers (2.5 cm loose), ice and rock nothing is set down.
    /// </summary>
    public static class SnowBury
    {
        /// <summary>the loose depth (m) from which the board sets down (2 in: over a groomer's 2.5 cm), and all in by (4 in)</summary>
        public const double BURY_FROM = 0.05, BURY_FULL = 0.1;
        /// <summary>
        /// the tail's share of the depth slow and planed (planing from TAIL_PLANE_FROM m/s), at most TAIL_FAST m by
        /// TAIL_FAST_SPEED m/s, never past TAIL_MAX of it
        /// </summary>
        const double TAIL_SLOW = 0.8, TAIL_PLANED = 0.45, TAIL_PLANE_FROM = 3, TAIL_FAST = 0.04, TAIL_FAST_SPEED = 22, TAIL_MAX = 0.9;
        /// <summary>
        /// the nose's share of the depth slow (none planing), the nose-down pitch past the tail a full dig takes it to,
        /// the most nose-up pitch (rad)
        /// </summary>
        const double NOSE_SLOW = 0.1, NOSE_DIG = 3 * Math.PI / 180, PITCH_MAX = 12 * Math.PI / 180;

        /// <summary>
        /// the board's middle below the surface (m), its nose-up pitch (rad), and the tail and nose below the surface
        /// (m; the nose can be above, negative)
        /// </summary>
        public struct Shape { public double sink, pitch, tail, nose; }

        /// <summary>0 under BURY_FROM of loose snow, 1 from BURY_FULL</summary>
        public static double Gate(double depth) => Geom2D.SmoothStep(depth, BURY_FROM, BURY_FULL);

        /// <summary>
        /// the board, `half` m from its middle to each end, in `depth` m of loose snow at `speed` m/s with the nose dig
        /// `dig` (0..1)
        /// </summary>
        public static Shape At(double depth, double speed, double dig, double half)
        {
            double g = Gate(depth);
            if (g <= 0) return default;
            double planing = Geom2D.SmoothStep(speed, TAIL_PLANE_FROM, Tuning.PlaneSpeed);
            double tail = depth * (TAIL_SLOW + (TAIL_PLANED - TAIL_SLOW) * planing);
            tail += (Math.Min(tail, TAIL_FAST) - tail) * Geom2D.SmoothStep(speed, Tuning.PlaneSpeed, TAIL_FAST_SPEED);
            tail = Math.Min(tail, TAIL_MAX * depth);
            double nose = depth * NOSE_SLOW * (1 - planing);
            nose += (Math.Min(tail + 2 * half * Math.Sin(NOSE_DIG), TAIL_MAX * depth) - nose) * Math.Max(0, Math.Min(1, dig));
            nose = Math.Max(nose, tail - 2 * half * Math.Sin(PITCH_MAX)); // no steeper than PITCH_MAX
            var o = new Shape { tail = g * tail, nose = g * nose };
            o.sink = (o.tail + o.nose) / 2;
            o.pitch = Math.Asin((o.tail - o.nose) / (2 * half));
            return o;
        }
    }

    /// <summary>
    /// FEAT-152: the sag in the snow held ahead of a buried board (TS powderHold, for Deform.setDeformHold): its centre and
    /// travel direction (pack x east, y north) and its strength 0..1
    /// </summary>
    public struct PowderHold { public double x, y, fx, fy, k; }

    /// <summary>
    /// FEAT-152 (TS riderView/Effects.ts setDown) and FEAT-110 (RiderView.update's flip): in loose snow the whole rider is
    /// drawn set down into it, lowered along the snow normal by the board's middle and pitched nose up about it, so the legs
    /// stay on the bindings; visual only, the physics, tracks and cameras keep the surface. The rider's materials
    /// (RiderSnow.shader) turn to snow below the untouched surface, and the sag ahead of the board is held for the snow
    /// deformation. In the air a flip turns the rider and board about the board's side axis through the hips.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>
        /// the set-down eases with this time constant (s); the cover is all in once the tail is COVER_FULL down, the
        /// hold from HOLD_FULL (m)
        /// </summary>
        const float BURY_TAU = 0.1f, COVER_FULL = 0.03f, HOLD_FULL = 0.05f;
        /// <summary>a full press moves the held sag this far (m) toward the end that is down</summary>
        const float HOLD_SHIFT = 0.35f;
        /// <summary>FEAT-110: the flip's pivot, about the hips, above the board (m)</summary>
        const float FLIP_PIVOT = 0.7f;
        static readonly int SnowOriginId = Shader.PropertyToID("_RiderSnowOrigin"), SnowNId = Shader.PropertyToID("_RiderSnowN"),
            SnowCoverKId = Shader.PropertyToID("_RiderSnowCoverK");

        /// <summary>
        /// how far the board is drawn down into the snow (m, its middle, along the normal) and its nose-up pitch (rad),
        /// eased
        /// </summary>
        public float Bury { get; private set; }
        public float BuryPitch { get; private set; }
        /// <summary>0..1 the snow cover on the rider's materials this frame</summary>
        public float SnowCover { get; private set; }
        /// <summary>the sag held ahead of the buried board; the session passes the player's on to the snow deformation</summary>
        public PowderHold PowderHold { get; private set; }
        float coverSet = -1;
        readonly bool snowCovered;

        /// <summary>
        /// after the board is on the ground normal: the set-down, the cover and the hold. `n` the drawn snow normal,
        /// `f` the rig's forward
        /// </summary>
        void SetDown(SimRider r, float dt, bool seated, Vector3 n, Vector3 f)
        {
            bool set = r.OnGround && !seated && r.Crashed <= 0;
            var b = SnowBury.At(set ? r.Snow.depth : 0, r.Speed, r.NoseSink, TIP_HALF);
            // the chair and the ragdoll start from the surface
            if (seated || r.Crashed > 0) { Bury = (float)b.sink; BuryPitch = (float)b.pitch; }
            else
            {
                float e = 1 - Mathf.Exp(-dt / BURY_TAU);
                Bury += ((float)b.sink - Bury) * e;
                BuryPitch += ((float)b.pitch - BuryPitch) * e;
            }
            // the untouched snow under the rider: the cover's surface (in the air, the snow under it)
            var surf = Group.position;
            if (!r.OnGround && Ground != null)
            {
                double g = Ground.groundHeight(r.X, r.Y);
                if (!double.IsNaN(g)) surf.y = WorldFrame.ToUnity(r.X, r.Y, g).y;
            }
            // nose up about the rig's side axis: the travel end is the rig's nose, or its tail drawn turned round
            if (Mathf.Abs(BuryPitch) > 1e-5f) Group.rotation *= Euler(Facing * BuryPitch, 0, 0);
            if (Bury > 1e-5f) Group.position -= n * Bury;
            float tail = Mathf.Max(0, Bury + TIP_HALF * Mathf.Sin(Mathf.Abs(BuryPitch))); // the deeper end
            SnowCover = Mathf.Min(1, tail / COVER_FULL);
            Cover(surf, WorldFrame.Dir(r.Normal).normalized);
            // the sag held ahead along the travel (slow, the board's travel end); a press moves it to the end that is down
            double sp = Math.Sqrt(r.Vx * r.Vx + r.Vy * r.Vy), fx, fy;
            if (sp > 0.5) { fx = r.Vx / sp; fy = r.Vy / sp; }
            else { double l = Math.Sqrt(f.x * f.x + f.z * f.z); if (l == 0) l = 1; fx = Facing * f.x / l; fy = Facing * f.z / l; }
            double shift = HOLD_SHIFT * Math.Max(-1, Math.Min(1, r.Lean));
            PowderHold = new PowderHold { x = r.X + fx * shift, y = r.Y + fy * shift, fx = fx, fy = fy, k = Math.Min(1, tail / HOLD_FULL) };
        }

        /// <summary>
        /// the cover for the RiderSnow shader, whose values are global: only the player's rider is on it (the ghost and the
        /// people are plain Lit), so only a view drawn in it writes them, and only while on or as it turns off
        /// </summary>
        void Cover(Vector3 origin, Vector3 normal)
        {
            if (!snowCovered || (SnowCover <= 0 && coverSet == 0)) return;
            Shader.SetGlobalVector(SnowOriginId, origin);
            Shader.SetGlobalVector(SnowNId, normal);
            Shader.SetGlobalFloat(SnowCoverKId, SnowCover);
            coverSet = SnowCover;
        }

        /// <summary>
        /// FEAT-110: in the air the flip pitches the rider and board about the board's side axis through the hips; a
        /// front flip (+) puts the nose down
        /// </summary>
        void AirFlip(SimRider r)
        {
            if (r.OnGround || r.Flip == 0) return;
            var pivot = baseQ * V(0, FLIP_PIVOT, 0);
            Group.rotation *= Euler(-(float)r.Flip * Facing, 0, 0); // the physics flip is about the heading's side axis
            Group.position += pivot - Group.rotation * V(0, FLIP_PIVOT, 0);
        }
    }
}
