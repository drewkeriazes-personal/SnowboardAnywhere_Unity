using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// A riding pose (TS world/RiderModel.ts Pose): joint angles for the pelvis, spine, head and arms (FK). On the snow the
    /// legs are solved by IK to the bindings, so the hip and knee angles only stand when seated. Euler angles are in rad
    /// in three.js's frame and convention (RigMath converts them); elbows and knees in degrees, as TS keeps them.
    /// Stance: the board's nose is three.js -z, and a regular rider stands sideways with the chest toward +x.
    /// </summary>
    public sealed class Pose
    {
        public float hipsY;
        public Vector3 hipsRot, torso, head, lShoulder, rShoulder, lHip, rHip;
        public float lElbow, rElbow, lKnee, rKnee;

        public Pose Copy(Pose s)
        {
            hipsY = s.hipsY; hipsRot = s.hipsRot; torso = s.torso; head = s.head; lShoulder = s.lShoulder; rShoulder = s.rShoulder;
            lHip = s.lHip; rHip = s.rHip; lElbow = s.lElbow; rElbow = s.rElbow; lKnee = s.lKnee; rKnee = s.rKnee;
            return this;
        }

        /// <summary>this moves `t` of the way to `b` (TS lerpPose(this, this, b, t))</summary>
        public void LerpTo(Pose b, float t)
        {
            hipsY += (b.hipsY - hipsY) * t;
            hipsRot += (b.hipsRot - hipsRot) * t; torso += (b.torso - torso) * t; head += (b.head - head) * t;
            lShoulder += (b.lShoulder - lShoulder) * t; rShoulder += (b.rShoulder - rShoulder) * t;
            lElbow += (b.lElbow - lElbow) * t; rElbow += (b.rElbow - rElbow) * t;
            lHip += (b.lHip - lHip) * t; rHip += (b.rHip - rHip) * t;
            lKnee += (b.lKnee - lKnee) * t; rKnee += (b.rKnee - rKnee) * t;
        }

        /// <summary>this times k, every channel (an offset pose decaying)</summary>
        public void Scale(float k)
        {
            hipsY *= k; hipsRot *= k; torso *= k; head *= k; lShoulder *= k; rShoulder *= k; lHip *= k; rHip *= k;
            lElbow *= k; rElbow *= k; lKnee *= k; rKnee *= k;
        }

        /// <summary>this plus k times b, every channel</summary>
        public void Add(Pose b, float k)
        {
            hipsY += b.hipsY * k; hipsRot += b.hipsRot * k; torso += b.torso * k; head += b.head * k;
            lShoulder += b.lShoulder * k; rShoulder += b.rShoulder * k; lHip += b.lHip * k; rHip += b.rHip * k;
            lElbow += b.lElbow * k; rElbow += b.rElbow * k; lKnee += b.lKnee * k; rKnee += b.rKnee * k;
        }
    }

    /// <summary>
    /// A discipline's pose table (TS RiderModel.ts POSES and SKI_POSES), angles as written there in degrees. The skier's
    /// has no press poses: a press only tips the skis (FEAT-112).
    /// </summary>
    public sealed class PoseTable
    {
        public Pose neutral, tuck, carveToe, carveHeel, carveToeDeep, carveHeelDeep, crouch, squat, air, grab, land, pressTail, pressNose, crash;
    }

    /// <summary>The snowboard and ski pose tables</summary>
    public static class Poses
    {
        static Vector3 E(float x, float y, float z) => new Vector3(x, y, z) * RigMath.D2R;

        static Pose P(float hipsY, Vector3 hipsRot, Vector3 torso, Vector3 head, Vector3 lShoulder, Vector3 rShoulder, float lElbow, float rElbow,
            Vector3 lHip, Vector3 rHip, float lKnee, float rKnee) => new Pose
            {
                hipsY = hipsY, hipsRot = hipsRot, torso = torso, head = head, lShoulder = lShoulder, rShoulder = rShoulder, lElbow = lElbow,
                rElbow = rElbow, lHip = lHip, rHip = rHip, lKnee = lKnee, rKnee = rKnee,
            };

        /// <summary>Stance sideways: the hips yaw 90 so the chest faces +x</summary>
        public static readonly PoseTable Board = new PoseTable
        {
            neutral = P(0.92f, E(4, -90, 0), E(8, 45, 0), E(-6, 40, 0), E(10, 0, -55), E(10, 0, 55), 25, 25, E(18, 0, -11), E(18, 0, 11), 35, 35),
            tuck = P(0.68f, E(12, -90, 0), E(45, 40, 0), E(-35, 45, 0), E(60, 0, -20), E(60, 0, 20), 90, 90, E(60, 0, -11), E(60, 0, 11), 95, 95),
            carveToe = P(0.84f, E(6, -90, 0), E(-14, 50, 0), E(-4, 50, 0), E(-10, 0, -85), E(-10, 0, 40), 20, 60, E(35, 0, -11), E(35, 0, 11), 60, 60),
            carveHeel = P(0.79f, E(-6, -90, 0), E(16, 35, 0), E(-4, 35, 0), E(20, 0, -45), E(20, 0, 85), 50, 20, E(50, 0, -11), E(50, 0, 11), 75, 75),
            // FEAT-126 hard carve at full lean: hips low, the chest angulated back up the slope from the legs, head near level
            carveToeDeep = P(0.56f, E(10, -90, 0), E(-24, 50, 0), E(-22, 50, 0), E(50, 0, -30), E(35, 0, 30), 15, 40, E(80, 0, -11), E(80, 0, 11), 115, 115),
            carveHeelDeep = P(0.54f, E(0, -90, 0), E(26, 35, 0), E(14, 35, 0), E(50, 0, -25), E(35, 0, 20), 25, 35, E(85, 0, -11), E(85, 0, 11), 115, 115),
            crouch = P(0.55f, E(8, -90, 0), E(30, 45, 0), E(-25, 45, 0), E(-30, 0, -60), E(-30, 0, 60), 40, 40, E(75, 0, -11), E(75, 0, 11), 110, 110),
            // FEAT-111 deep squat: hips low over the board, back straight and leaned, arms out in front, head up
            squat = P(0.3f, E(22, -90, 0), E(18, 45, 0), E(-30, 45, 0), E(70, 0, -25), E(70, 0, 25), 20, 20, E(115, 0, -11), E(115, 0, 11), 140, 140),
            air = P(0.78f, E(0, -90, 0), E(10, 40, 0), E(-15, 40, 0), E(-40, 0, -110), E(-40, 0, 110), 20, 20, E(50, 0, -11), E(50, 0, 11), 85, 85),
            grab = P(0.6f, E(10, -90, 0), E(40, 40, 10), E(-30, 40, 0), E(30, 0, -40), E(80, 0, 30), 30, 10, E(85, 0, -11), E(85, 0, 11), 125, 125),
            land = P(0.5f, E(8, -90, 0), E(35, 45, 0), E(-25, 45, 0), E(20, 0, -50), E(20, 0, 50), 60, 60, E(85, 0, -11), E(85, 0, 11), 125, 125),
            // FEAT-125 press over the tail (ollie load) or the nose: added to the riding pose as offsets from neutral, the arms out to balance
            pressTail = P(0.92f, E(2, -90, -20), E(-2, 50, 0), E(-12, 45, 0), E(15, 0, -112), E(-25, 0, 128), 15, 25, E(18, 0, -11), E(18, 0, 11), 35, 35),
            pressNose = P(0.92f, E(6, -90, 20), E(12, 40, 0), E(-14, 40, 0), E(-25, 0, -128), E(15, 0, 112), 25, 15, E(18, 0, -11), E(18, 0, 11), 35, 35),
            crash = P(0.3f, E(-70, -40, 60), E(30, 20, 20), E(20, 0, 0), E(-80, 0, -120), E(40, 0, 140), 90, 30, E(30, 0, -11), E(-20, 0, 11), 60, 20),
        };

        /// <summary>The skier's: a forward stance (no hips yaw), the poles held forward</summary>
        public static readonly PoseTable Ski = new PoseTable
        {
            neutral = P(0.94f, E(4, 0, 0), E(12, 0, 0), E(-8, 0, 0), E(35, 0, -15), E(35, 0, 15), 50, 50, E(22, 0, -1.8f), E(22, 0, 1.8f), 35, 35),
            tuck = P(0.66f, E(15, 0, 0), E(60, 0, 0), E(-50, 0, 0), E(75, 0, -10), E(75, 0, 10), 110, 110, E(70, 0, -1.2f), E(70, 0, 1.2f), 100, 100),
            carveToe = P(0.84f, E(6, 0, 12), E(18, 0, -14), E(-8, 0, -4), E(30, 0, -40), E(30, 0, 10), 50, 60, E(35, 0, -6), E(45, 0, 1.2f), 55, 75),
            carveHeel = P(0.84f, E(6, 0, -12), E(18, 0, 14), E(-8, 0, 4), E(30, 0, -10), E(30, 0, 40), 60, 50, E(45, 0, -1.2f), E(35, 0, 6), 75, 55),
            // FEAT-126 hard carve at full lean: hips low and rolled into the turn, chest angulated back over the outside ski
            carveToeDeep = P(0.62f, E(12, 0, 18), E(24, 0, -26), E(-14, 0, -16), E(45, 0, -35), E(40, 0, 15), 55, 60, E(60, 0, -6), E(70, 0, 1.2f), 90, 110),
            carveHeelDeep = P(0.62f, E(12, 0, -18), E(24, 0, 26), E(-14, 0, 16), E(40, 0, -15), E(45, 0, 35), 60, 55, E(70, 0, -1.2f), E(60, 0, 6), 110, 90),
            crouch = P(0.55f, E(8, 0, 0), E(35, 0, 0), E(-25, 0, 0), E(-10, 0, -20), E(-10, 0, 20), 40, 40, E(80, 0, -1.8f), E(80, 0, 1.8f), 115, 115),
            squat = P(0.32f, E(22, 0, 0), E(18, 0, 0), E(-30, 0, 0), E(70, 0, -15), E(70, 0, 15), 20, 20, E(115, 0, -1.8f), E(115, 0, 1.8f), 140, 140),
            air = P(0.8f, E(0, 0, 0), E(10, 0, 0), E(-10, 0, 0), E(-20, 0, -70), E(-20, 0, 70), 30, 30, E(45, 0, -2.4f), E(45, 0, 2.4f), 70, 70),
            grab = P(0.62f, E(10, 0, 0), E(45, 0, 0), E(-30, 0, 0), E(70, 0, -20), E(70, 0, 20), 20, 20, E(90, 0, -2.4f), E(90, 0, 2.4f), 120, 120),
            land = P(0.52f, E(8, 0, 0), E(40, 0, 0), E(-25, 0, 0), E(30, 0, -30), E(30, 0, 30), 70, 70, E(85, 0, -1.8f), E(85, 0, 1.8f), 125, 125),
            crash = P(0.3f, E(-70, 40, 60), E(30, 0, 20), E(20, 0, 0), E(-80, 0, -120), E(40, 0, 140), 90, 30, E(30, 0, -12), E(-20, 0, 15), 60, 20),
        };

        // ---- on foot, either gear: the legs are IK to the gait's feet, so the hip and knee angles are zero
        public static readonly Pose Walk = P(0.97f, E(3, 0, 0), E(4, 0, 0), E(-4, 0, 0), E(0, 0, -6), E(0, 0, 6), 15, 15,
            Vector3.zero, Vector3.zero, 0, 0);
        public static readonly Pose Sprint = P(0.93f, E(10, 0, 0), E(10, 0, 0), E(-14, 0, 0), E(0, 0, -10), E(0, 0, 10), 80, 80,
            Vector3.zero, Vector3.zero, 0, 0);
        /// <summary>scrambling up a steep pitch: low, bent well forward, head up; the free hand is IK to the snow</summary>
        public static readonly Pose Crawl = P(0.68f, E(30, 0, 0), E(40, 0, 0), E(-45, 0, 0), E(60, 0, -10), E(30, 0, 10), 30, 30,
            Vector3.zero, Vector3.zero, 0, 0);
        // ---- seated on a chair or in a gondola (TS POSES.seated and SKI_POSES.seated): facing ahead, the legs by FK
        /// <summary>The snowboarder seated: no hips yaw, so the chest faces the heading; the chest turned a little to the board</summary>
        public static readonly Pose BoardSeated =
            P(0.42f, E(0, 0, 0), E(5, 20, 0), E(0, 0, 0), E(-20, 0, -15), E(-20, 0, 15), 70, 70, E(85, 0, -11), E(85, 0, 11), 60, 60);
        /// <summary>The skier seated</summary>
        public static readonly Pose SkiSeated =
            P(0.42f, E(0, 0, 0), E(5, 0, 0), E(0, 0, 0), E(-20, 0, -15), E(-20, 0, 15), 70, 70, E(85, 0, -3), E(85, 0, 3), 60, 60);
    }
}
