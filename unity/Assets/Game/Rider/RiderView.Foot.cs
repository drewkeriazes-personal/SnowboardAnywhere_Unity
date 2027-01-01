using System;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The rider on foot, driven by the sim's FootU (0 strapped in, 1 walking with the gear carried): the unstrap and
    /// strap-in, the walk, sprint and scramble on the gait's feet, the gear carried, the mantle, squat and slip. Port of
    /// game/src/world/riderView/FootPose.ts and Effects.ts footSnow.
    /// </summary>
    public sealed partial class RiderView
    {
        /// <summary>walking, the pelvis moves at most this far (m) toward a foot out of reach</summary>
        const float WalkNudge = 0.25f;
        /// <summary>the knees point along the feet, splayed out by this share of the body's right</summary>
        const float KneeSplay = 0.15f;
        /// <summary>the share of the boot sink FootSteps sits its soles down by (GaitInput's default)</summary>
        const float StepsSoleShare = 0.6f;
        static readonly Quaternion SkiFlip = Quaternion.AngleAxis(180, Vector3.forward);

        /// <summary>
        /// the gait the boots stand on and the bootprints come from (the ride passes its BootTrail's); the view steps it
        /// every frame it has <see cref="Ground"/>. Without one the view makes its own.
        /// </summary>
        public FootSteps Steps { get; set; }
        bool _footActive;
        /// <summary>0..1 eased into the scramble, the board on the shoulder (sprinting), a slip</summary>
        float _crawl, _shoulder, _slip;
        /// <summary>the hips' sway clock (s, advanced by dt, so a scripted walk poses the same every run); the boots' snow cover</summary>
        float _footSwayT, _footCover;
        readonly Pose _walk = new Pose(), _cycleKeep = new Pose();
        readonly double[] _footN = new double[3];
        Follow[] _ridingFollows;

        /// <summary>
        /// Before the riding pass: on foot or stepping on or off the board it draws the rider and returns true; strapped
        /// in it puts the gear back in its riding place once. Needs the ground, as the gait does.
        /// </summary>
        bool DrawOnFoot(SimRider r, float dt, bool seated)
        {
            if (Ground == null) return false;
            Steps ??= new FootSteps((x, y) => Ground.groundHeight(x, y));
            Steps.Update(r, dt, seated);
            float u = seated ? 0 : (float)r.FootU;
            if (u <= 0)
            {
                if (_footActive) LeaveFoot();
                return false;
            }
            // the board is flat while carried
            if (Board && flex != 0) { flex = flexV = 0; Rig.flex.Bend(0, flexDir); }
            UpdateFoot(r, dt, u);
            return true;
        }

        /// <summary>
        /// The unstrap plays `u` forward over 0.8 s and the strap-in backward over 1 s: the crouch to the bindings
        /// (u 0.08..0.78), the front foot off (0.38..0.6), the back foot (0.5..0.72), the body turning to face forward
        /// (0.38..0.75), the hands taking the gear (0.55..0.75) and lifting it to the carry (0.72..1). At 1 the walk runs.
        /// </summary>
        void UpdateFoot(SimRider r, float dt, float u)
        {
            _footActive = true;
            Group.position = WorldFrame.ToUnity(r.X, r.Y, r.Z);
            float deep = FootSnow(r, dt);
            // upright walking; on the board's slope frame until the gear leaves the snow
            float lift = Smooth(0.72f, 1, u);
            var n = Vector3.Lerp(WorldFrame.Dir(r.Normal), Vector3.up, lift).normalized;
            var f = new Vector3(Mathf.Sin((float)r.Heading), 0, Mathf.Cos((float)r.Heading));
            f = (f - n * Vector3.Dot(f, n)).normalized;
            var right = Vector3.Cross(n, f).normalized;
            Group.rotation = Quaternion.Slerp(Group.rotation, Quaternion.LookRotation(f, n), Ease(12, dt));
            baseQ = Group.rotation; // no swing when strapping back in
            // the riding follows snap when strapping back in
            _ridingFollows ??= new[] { leanF, rollF, yawLeadF, spinLeadF, edgeUpperF, edgeHipsF, hipZF, balF, tipF };
            foreach (var fl in _ridingFollows) fl.Snap(0);
            balance.Reset();
            Sway.Reset(0); LeanAngle = EdgeUpper = 0;
            twist = 0; visLive = false;
            Lean.localPosition = Vector3.zero; Lean.localRotation = Quaternion.identity;

            var gait = Steps.gait;
            // deep powder sits the soles down by the whole boot sink (0.6 of it in shallower snow)
            float soleShare = 0.6f + 0.4f * deep;
            float speed = (float)gait.speed, stand = Smooth(0.38f, 0.75f, u), sprint = Smooth(1.6f, 3.4f, speed);
            FootPoseTarget(r, dt, u, soleShare, stand, sprint);
            pose.LerpTo(target, Ease(12, dt));
            Blend.Clear(); // on foot eases the pose itself; riding resumes from it, as after a crash
            float a = Smooth(0.85f, 1, u) * Mathf.Min(1, speed / 1.2f), ph = (float)gait.phase * Mathf.PI * 2;
            WalkCycleFK(dt, a, ph, sprint);

            if (lift <= 0) RestGear();
            PlaceFeet(r, u, soleShare, right);
            var carry = Board ? GearCarry.Board : GearCarry.Ski;
            if (lift > 0) CarryGear(carry, lift, ph, a);
            float hold = Smooth(0.55f, 0.75f, u);
            var grip = Board ? Grip.Lerp(carry.RightGrip, GearCarry.ShoulderGrip, _shoulder).Outward(Rig.EdgeOut) : carry.RightGrip;
            HandTo(1, Rig.board.localToWorldMatrix, grip, hold);
            if (_crawl > 0.02f) FreeHandOnSnow(r, ph, _crawl * hold);
            if (!Board) PolesInFreeHand(hold);
        }

        /// <summary>
        /// The standing pose into <see cref="target"/>: the riding stance blended to the walk, sprint and scramble, with
        /// the crouch to reach the bindings, the squat, the mantle, a slip and the lean up a climb
        /// </summary>
        void FootPoseTarget(SimRider r, float dt, float u, float soleShare, float stand, float sprint)
        {
            var t = target.Copy(P.neutral);
            _crawl += ((r.Crawling ? 1 : 0) - _crawl) * Ease(5, dt);
            _shoulder += ((r.Sprinting && !r.Crawling && Board ? 1 : 0) - _shoulder) * Ease(4, dt);
            _slip += ((r.Slipping ? 1 : 0) - _slip) * Ease(8, dt);
            _walk.Copy(Poses.Walk).LerpTo(Poses.Sprint, sprint);
            if (_crawl > 0.001f) _walk.LerpTo(Poses.Crawl, _crawl);
            t.LerpTo(_walk, stand);
            float crouch = u > 0.08f && u < 0.78f ? Mathf.Sin(Mathf.PI * (u - 0.08f) / 0.7f) : 0;
            // sitting back into a slip
            t.hipsY -= 0.3f * crouch + soleShare * (float)r.Sink * stand + 0.12f * _slip;
            float squat = (float)r.Squat;
            if (squat > 0) { t.hipsY -= 0.45f * squat; t.hipsRot.x += 0.3f * squat; t.torso.x += 0.35f * squat; }
            // a mantle reaches up to the edge, pulls the knees up through the middle, then stands
            float mantle = (float)r.Mantle;
            if (mantle > 0)
            {
                float reach = Mathf.Max(0, 1 - mantle / 0.5f), knee = Mathf.Sin(Mathf.PI * mantle);
                t.hipsY -= 0.35f * knee; t.torso.x += 0.5f * knee;
                t.lShoulder.x += 2.2f * reach + 0.8f * knee; t.lShoulder.z *= 0.4f;
                t.rShoulder.x += 2.2f * reach + 0.8f * knee; t.rShoulder.z *= 0.4f;
            }
            double nz = Math.Max(0.2, r.Normal[2]);
            float grade = (float)(-(r.Normal[0] * Math.Sin(r.Heading) + r.Normal[1] * Math.Cos(r.Heading)) / nz);
            t.hipsRot.x += 0.35f * crouch;
            // leaning into a climb at walking pace
            float pace = Mathf.Min(1, (float)Steps.gait.speed);
            t.torso.x += 0.5f * crouch - 0.25f * _slip + 0.4f * Mathf.Clamp(grade, 0, 0.8f) * stand * pace;
            t.lShoulder.x += 0.9f * crouch; t.lShoulder.z *= 1 - crouch * 0.7f;
            t.rShoulder.x += 0.9f * crouch; t.rShoulder.z *= 1 - crouch * 0.7f;
        }

        /// <summary>
        /// FK with the walk cycle on top, not smoothed: the hips bob, the pelvis and shoulders counter-rotate and the free
        /// arm swings, by `a` (0 standing) at the gait's phase `ph` (rad)
        /// </summary>
        void WalkCycleFK(float dt, float a, float ph, float sprint)
        {
            _cycleKeep.Copy(pose);
            var p = pose;
            float cos = Mathf.Cos(ph), sin = Mathf.Sin(ph);
            float bob = 0.018f + 0.012f * Mathf.Min(4, (float)Steps.gait.speed);
            p.hipsY += -bob * Mathf.Cos(2 * ph) * a + Mathf.Sin((_footSwayT += dt) * 2.1f) * 0.004f;
            p.hipsRot.y -= 0.1f * cos * a; p.hipsRot.z += 0.04f * sin * a;
            p.torso.y += 0.12f * cos * a;
            float swing = (0.3f + 0.5f * sprint) * a;
            p.lShoulder.x -= swing * cos; p.rShoulder.x += swing * cos;
            ApplyFK(p, 0, 0);
            pose.Copy(_cycleKeep);
        }

        /// <summary>
        /// The boots on the gait's feet by IK, the knees along them; stepping off (or onto) the board each boot moves
        /// between its binding and the snow beside the board with a little lift
        /// </summary>
        void PlaceFeet(SimRider r, float u, float soleShare, Vector3 right)
        {
            float lf = Smooth(0.38f, 0.6f, u), rf = Smooth(0.5f, 0.72f, u);
            float sinkFix = (soleShare - StepsSoleShare) * (float)r.Sink;
            Vector3 la = default, ra = default;
            Quaternion lq = default, rq = default;
            for (int i = 0; i < 2; i++)
            {
                var ft = Steps.gait.feet[i];
                var (a, q) = FootTarget(ft.x, ft.y, ft.z - sinkFix, ft.yaw, ft.pitch);
                float k = i == 0 ? lf : rf;
                if (k < 1)
                {
                    var bind = i == 0 ? Rig.ankleL : Rig.ankleR;
                    a = Vector3.Lerp(bind.position, a, k) + Vector3.up * (0.12f * Mathf.Sin(Mathf.PI * k));
                    q = Quaternion.Slerp(bind.rotation, q, k);
                }
                if (i == 0) { la = a; lq = q; } else { ra = a; rq = q; }
            }
            var fwd = Group.rotation * Vector3.forward;
            FootGap = RiderIK.SolveLegs(Rig, la, ra, lq, rq, fwd - right * KneeSplay, fwd + right * KneeSplay,
                u >= 1 ? WalkNudge : float.PositiveInfinity);
        }

        /// <summary>
        /// a sole's centre (pack) and the boot's yaw and pitch (+ toe up) to the ankle and the boot's rotation, on the
        /// snow's slope
        /// </summary>
        (Vector3 ankle, Quaternion boot) FootTarget(double x, double y, double z, double yaw, double pitch)
        {
            var n = WorldFrame.Dir(Ground.groundNormal(x, y, _footN)).normalized;
            var q = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.AngleAxis((float)yaw * Mathf.Rad2Deg, Vector3.up)
                * Euler((float)pitch, 0, 0);
            return (q * V(0, RiderRig.ANKLE_H, SOLE_FWD) + WorldFrame.ToUnity(x, y, z), q);
        }

        /// <summary>
        /// The gear from its place on the snow (identity under the lean) to the carry, which rides on the chest, by
        /// `lift`; up on the shoulder sprinting; with a little sway in the stride
        /// </summary>
        void CarryGear(GearCarry carry, float lift, float ph, float a)
        {
            var chest = Rig[B.Spine2];
            // bent over in a scramble the carry keeps the body's upright frame, so the gear does not tip into the slope
            var refQ = Quaternion.Slerp(chest.rotation, Group.rotation, _crawl);
            var sway = Euler(0, 0.06f * Mathf.Sin(ph) * a, 0) * Quaternion.Slerp(carry.Rotation, carry.CrawlRotation, _crawl);
            var pos = carry.Position + Vector3.up * (carry.CrawlLift * _crawl);
            if (Board && _shoulder > 0.001f)
            {
                // a smaller stride sway up on the shoulder
                sway = Quaternion.Slerp(sway, Euler(0, 0.03f * Mathf.Sin(ph) * a, 0) * GearCarry.ShoulderRotation, _shoulder);
                pos = Vector3.Lerp(pos, GearCarry.ShoulderPosition, _shoulder);
            }
            if (!Board) pos -= sway * carry.Balance;
            var at = Lean.InverseTransformPoint(chest.position + refQ * pos);
            var rot = Quaternion.Inverse(Lean.rotation) * refQ * sway;
            Rig.board.localPosition = at * lift;
            Rig.board.localRotation = Quaternion.Slerp(Quaternion.identity, rot, lift);
            if (Board) { Rig.flex.Bend(0, -1, lift); return; }
            // the skis come together, bases touching
            Rig.RestCarriers();
            for (int i = 0; i < Rig.carriers.Length; i++)
            {
                var c = Rig.carriers[i];
                c.localPosition *= 1 - lift;
                if (i == 1) c.localRotation = Quaternion.Slerp(Quaternion.identity, SkiFlip, lift);
            }
        }

        /// <summary>scrambling, the free (left) hand goes to the snow ahead, lifting in step with the feet</summary>
        void FreeHandOnSnow(SimRider r, float ph, float w)
        {
            double h = r.Heading, reach = 0.5 + 0.15 * Math.Cos(ph);
            double px = r.X + Math.Sin(h) * reach - Math.Cos(h) * 0.25, py = r.Y + Math.Cos(h) * reach + Math.Sin(h) * 0.25;
            double gz = Ground.groundHeight(px, py);
            if (double.IsNaN(gz)) return;
            // the palm on the snow, the fingers up the hill
            var n = WorldFrame.Dir(Ground.groundNormal(px, py, _footN)).normalized;
            var at = Matrix4x4.TRS(WorldFrame.ToUnity(px, py, gz + 0.08 * Math.Max(0, Math.Sin(ph))),
                Quaternion.FromToRotation(Vector3.up, n) * Quaternion.AngleAxis((float)h * Mathf.Rad2Deg, Vector3.up), Vector3.one);
            HandTo(0, at, Grip.Cupped(Vector3.zero, Vector3.down, Vector3.forward), w);
        }

        /// <summary>the skier carries both poles in the free (left) hand, hanging down and back</summary>
        void PolesInFreeHand(float hold)
        {
            var hand = Rig[B.LeftHand];
            if (hold > 0.5f && Rig.poleR.parent != hand) Rig.poleR.SetParent(hand, false);
            if (Rig.poleR.parent == hand)
            {
                Rig.poleL.localPosition = V(-0.012f, -0.06f, 0);
                Rig.poleR.localPosition = V(0.012f, -0.06f, 0);
            }
            for (int i = 0; i < 2; i++)
            {
                var dir = (Group.rotation * V(i == 0 ? -0.04f : 0.04f, -1, 0.35f)).normalized;
                (i == 0 ? Rig.poleL : Rig.poleR).rotation = Quaternion.FromToRotation(Vector3.down, dir);
            }
        }

        /// <summary>
        /// a hand (0 the left, 1 the right) to its hold on a thing at `frame`, by `w`: the wrist goes where the hold puts it by
        /// IK, then the hand turns onto the edge and opens
        /// </summary>
        void HandTo(int side, Matrix4x4 frame, in Grip grip, float w)
        {
            if (w <= 0) return;
            var (wrist, turn) = grip.On(frame, side);
            Reach(side, wrist, turn, w);
            Rig.HandOpen[side] = w;
        }

        /// <summary>an arm's wrist to `wrist` by IK, the elbow out and back, the hand turned to `turn` if given; by `w`</summary>
        void Reach(int side, Vector3 wrist, Quaternion? turn, float w)
        {
            if (w <= 0) return;
            Transform up = Rig[ARM[side]], lo = Rig[FORE_ARM[side]], end = Rig[HAND[side]];
            Quaternion keepUp = up.rotation, keepLo = lo.localRotation, keepEnd = end.localRotation;
            Rig.ReachArm(side, wrist, Rig[B.Spine2].rotation * V(side == 1 ? 0.7f : -0.7f, -1, 0.4f));
            if (turn.HasValue) RiderIK.TurnHand(lo, end, turn.Value);
            if (w >= 1) return;
            up.rotation = Quaternion.Slerp(keepUp, up.rotation, w);
            Rig.CarryShoulder(side);
            lo.localRotation = Quaternion.Slerp(keepLo, lo.localRotation, w);
            end.localRotation = Quaternion.Slerp(keepEnd, end.localRotation, w);
        }

        /// <summary>the board (or skis) back in its riding place under the lean</summary>
        void RestGear()
        {
            Rig.board.localPosition = Vector3.zero;
            Rig.board.localRotation = Quaternion.identity;
            Rig.RestCarriers();
        }

        /// <summary>back on the gear: it goes to its riding place, the poles back in their own hands</summary>
        void LeaveFoot()
        {
            RestGear();
            if (Rig.poleR != null)
            {
                if (Rig.poleR.parent != Rig[B.RightHand]) Rig.poleR.SetParent(Rig[B.RightHand], false);
                Rig.poleR.localPosition = Rig.poleL.localPosition = V(0, -0.06f, 0);
            }
            _footActive = false;
        }

        /// <summary>
        /// The snow on foot: the boots (the shins in deep snow) are covered from the loose snow's gate, eased; the board's
        /// set-down and its held sag are off. Returns the gate (0..1, 1 in deep powder).
        /// </summary>
        float FootSnow(SimRider r, float dt)
        {
            float gate = r.OnGround ? (float)SnowBury.Gate(r.Snow.depth) : 0;
            _footCover += (gate - _footCover) * (1 - Mathf.Exp(-dt / BURY_TAU));
            Bury = 0; BuryPitch = 0;
            var hold = PowderHold;
            hold.k = 0;
            PowderHold = hold;
            SnowCover = _footCover;
            var origin = Group.position;
            var normal = Vector3.up;
            if (_footCover > 0)
            {
                double g = Ground.groundHeight(r.X, r.Y);
                origin = WorldFrame.ToUnity(r.X, r.Y, double.IsNaN(g) ? r.Z : g);
                normal = WorldFrame.Dir(Ground.groundNormal(r.X, r.Y, _footN)).normalized;
            }
            Cover(origin, normal);
            return gate;
        }
    }
}
