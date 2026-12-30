using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// A park rider's bodies: the player's own poses, and those only the park's riders have, made from them: the other grabs, and the
    /// head and shoulders ahead of a spin with the arms pulled in, as people do to turn faster.
    /// </summary>
    public static class ParkPoses
    {
        /// <summary>how far the chest and the head are turned ahead of a spin, and the arms' lift in one (deg)</summary>
        const float Ahead = 32, Look = 30, Arm = 45, Elbow = 85;
        /// <summary>how far the chest is wound back before one, and how much of that the head looks back the other way (deg)</summary>
        const float Back = 50, Watch = 35;
        /// <summary>how much of the way from standing tall in the air to folded a spin is held: small turns faster</summary>
        const float Small = 0.5f;
        /// <summary>a melon goes behind the front leg: the chest turns to the nose and starts more upright (deg)</summary>
        const float MelonTurn = 40, MelonUp = 25;

        static readonly RiderBody.Pose[] Board = Table(Poses.Board), Ski = Table(Poses.Ski);

        /// <summary>`body` in one gear's poses, into `into`</summary>
        public static RiderBody.Pose Of(bool skis, ParkBody body, RiderBody.Pose into)
        {
            var table = skis ? Ski : Board;
            into.Copy(table[(int)body.From]).LerpTo(table[(int)body.To], (float)body.Step / ParkBody.Steps);
            return into;
        }

        static RiderBody.Pose[] Table(PoseTable t) => new[]
        {
            t.neutral, t.crouch, t.air, t.land, Indy(t), Melon(t), Other(Indy(t)), Spin(t, 1), Spin(t, -1),
            Wind(t.crouch, 1), Wind(t.crouch, -1),
        };

        /// <summary>the player's own grab, with the free arm up as it is in the air</summary>
        static RiderBody.Pose Indy(PoseTable t)
        {
            var p = new RiderBody.Pose().Copy(t.grab);
            p.lShoulder = t.air.lShoulder;
            p.lElbow = t.air.lElbow;
            return p;
        }

        /// <summary>the grab with the other hand: that arm does what this one did</summary>
        static RiderBody.Pose Other(RiderBody.Pose grab)
        {
            var p = new RiderBody.Pose().Copy(grab);
            p.lShoulder = Mirror(grab.rShoulder);
            p.rShoulder = Mirror(grab.lShoulder);
            (p.lElbow, p.rElbow) = (grab.rElbow, grab.lElbow);
            return p;
        }

        static RiderBody.Pose Melon(PoseTable t)
        {
            var p = Other(Indy(t));
            if (t == Poses.Ski) return p;
            p.torso.y += MelonTurn * RigMath.D2R;
            p.torso.x -= MelonUp * RigMath.D2R;
            return p;
        }

        static Vector3 Mirror(Vector3 e) => new Vector3(e.x, -e.y, -e.z);

        /// <summary>the shoulders wound back against a spin `way`, the arms along with them, the eyes still down the line</summary>
        static RiderBody.Pose Wind(RiderBody.Pose crouch, float way)
        {
            var p = new RiderBody.Pose().Copy(crouch);
            p.torso.y -= way * Back * RigMath.D2R;
            p.head.y += way * Watch * RigMath.D2R;
            p.lShoulder = new Vector3(-15, 0, -55) * RigMath.D2R;
            p.rShoulder = new Vector3(-15, 0, 55) * RigMath.D2R;
            return p;
        }

        /// <summary>`way`: 1 to the left, as the poses' yaw goes</summary>
        static RiderBody.Pose Spin(PoseTable t, float way)
        {
            var p = new RiderBody.Pose().Copy(t.air);
            p.LerpTo(t.crouch, Small);
            p.torso.y += way * Ahead * RigMath.D2R;
            p.head.y += way * Look * RigMath.D2R;
            p.lShoulder = new Vector3(20, 0, -Arm) * RigMath.D2R;
            p.rShoulder = new Vector3(20, 0, Arm) * RigMath.D2R;
            p.lElbow = p.rElbow = Elbow;
            return p;
        }
    }
}
