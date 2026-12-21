using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.Monster.EatTimeline;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The eat sequence (FEAT-100, port of game/src/world/Eat.ts) drawn: <see cref="EatTimeline"/>'s steps and cues on the
    /// monster's pose, its hands on TS's targets, the rider carried whole between them, the rip's snow and confetti, the
    /// board spat out to stick nose down in the snow, the burp's cloud. Gentle, the whole rider goes at the first bite.
    /// Otherwise the rip tears it in half: two copies of the rider as drawn at the catch
    /// (<see cref="RiderView.SplitCopy"/>), the top half in the right hand eaten at the first bite, the legs in the left at
    /// the second. <see cref="PlaceCamera"/> is the camera high in front of the monster, looking down at it, placed after
    /// the ride camera each frame (TS OutrunMode.afterCamera).
    /// </summary>
    public sealed class MonsterEat
    {
        /// <summary>the rider is held by the torso, this far over where its body is placed (m)</summary>
        const float CarryOff = 0.9f;
        /// <summary>the spat board (TS: a 0.26 x 0.024 x 1.56 box)</summary>
        static readonly Vector3 BoardSize = new Vector3(0.26f, 0.024f, 1.56f);
        /// <summary>the board's throw out of the mouth (m/s: forward, up, toward the lower side), fall (m/s^2) and tumble (rad/s)</summary>
        const float ThrowOut = 1.5f, ThrowUp = 5, ThrowSide = 4, Fall = 9.81f, Tumble = 6;
        /// <summary>the board lands this close over the snow, and stands this far up out of it, nose down, leaning 0.15 rad</summary>
        const float LandAt = 0.3f, StandAt = 0.55f, StandLean = 0.15f;

        readonly EatTimeline timeline = new EatTimeline();
        readonly PuffRing puffs;
        readonly Transform parent;

        public bool active { get; private set; }
        /// <summary>the card can show</summary>
        public bool done { get; private set; }
        /// <summary>the monster the sequence poses</summary>
        public int monster { get; private set; } = -1;
        /// <summary>where the rider is drawn (world) and whether it still is</summary>
        public Vector3 riderAt { get; private set; }
        public bool riderShown { get; private set; }
        /// <summary>which way the held rider (whole or a half) faces: toward the monster</summary>
        public Quaternion RiderFacing { get; private set; } = Quaternion.identity;
        /// <summary>the torn halves (null gentle, or with no rider view to tear)</summary>
        public Transform Top { get; private set; }
        public Transform Legs { get; private set; }
        /// <summary>the material the spat board is drawn in (the rider's board's)</summary>
        public Material BoardMaterial { get; set; }
        /// <summary>the spat board, once one was spat</summary>
        public Transform Board { get; private set; }
        /// <summary>the spat board has stuck in the snow</summary>
        public bool BoardStuck { get; private set; }

        /// <summary>seconds into the sequence, on its clock (the first half second at 0.3x)</summary>
        public float Clock => timeline.Clock;

        /// <summary>the cues fired and not yet heard, oldest first: the listener plays them and clears the list</summary>
        public List<Cue> Cues => timeline.Cues;

        double mx, my, mz, heading;
        Vector3 grabbed, lCatch, rCatch, boardV;
        Transform topGrip, legsGrip;
        bool posed, boardFlying;

        /// <param name="puffs">the bursts the snow and confetti go into (null: none)</param>
        /// <param name="parent">where the spat board is made</param>
        public MonsterEat(PuffRing puffs = null, Transform parent = null)
        {
            this.puffs = puffs;
            this.parent = parent;
        }

        /// <param name="rider">the rider as drawn, torn in half at the rip unless <paramref name="gentle"/> (null: carried whole)</param>
        public void Start(MonsterState m, double riderX, double riderY, double riderZ, RiderView rider = null, bool gentle = false)
        {
            active = true; done = false; monster = m.id; riderShown = true; posed = false;
            timeline.Begin();
            // the monster stands where it caught the rider, facing it
            mx = m.x; my = m.y; mz = m.z;
            heading = System.Math.Atan2(riderX - m.x, riderY - m.y);
            grabbed = riderAt = WorldFrame.ToUnity(riderX, riderY, riderZ);
            HideBoard();
            DropHalves();
            if (rider == null || gentle) return;
            // the halves are posed and dressed now, as the rider is at the catch, and shown from the rip
            Top = rider.SplitCopy(RiderHalf.Top, parent, out topGrip);
            Legs = rider.SplitCopy(RiderHalf.Legs, parent, out legsGrip);
            Top.gameObject.SetActive(false);
            Legs.gameObject.SetActive(false);
        }

        public void End()
        {
            active = false; done = false; monster = -1;
            timeline.Cues.Clear();
            HideBoard();
            DropHalves();
        }

        void DropHalves()
        {
            if (Top != null) RiderRig.Gone(Top.gameObject);
            if (Legs != null) RiderRig.Gone(Legs.gameObject);
            Top = Legs = topGrip = legsGrip = null;
        }

        void HideBoard()
        {
            boardFlying = BoardStuck = false;
            if (Board != null) Board.gameObject.SetActive(false);
        }

        static float Smooth(float x) => x * x * (3 - 2 * x);

        /// <summary>a frame of the sequence: the monster's pose, the rider's place, the cues' puffs and the board</summary>
        public void Update(MonsterView v, IGround ground, float dt)
        {
            if (!active) return;
            if (!posed) { posed = true; lCatch = v.lHand; rCatch = v.rHand; } // the hands as they were at the catch
            int heard = timeline.Cues.Count;
            float sdt = timeline.Advance(dt);
            var p = Pose(timeline.Clock);
            // TS reads the belly and the mouth off last frame's pose, before posing this one
            Vector3 belly = v.Belly, mouth = v.Mouth, chest = belly + Vector3.up * 0.5f;
            float hx = (float)System.Math.Sin(heading), hy = (float)System.Math.Cos(heading);
            Vector3 front = new Vector3(hx, 0, hy), right = new Vector3(hy, 0, -hx);
            Vector3 Hold(float side, float raise, float toMouth) =>
                Vector3.Lerp(chest + front + right * (side * 0.6f * (1 - toMouth)) + Vector3.up * (0.1f + 0.9f * raise), mouth, toMouth);
            Vector3 lh = Hold(-p.Spread, p.LRaise, p.LMouth), rh = Hold(p.Spread, p.RRaise, p.RMouth);
            if (!float.IsNaN(p.Pat))
            {
                lh = belly + front * (0.3f + p.Pat) - right * 0.3f;
                rh = belly + front * (0.3f + p.Pat) + right * 0.3f;
            }
            // the grab eases the hands in from where they were, where TS snaps them (a jump in slow motion reads as a glitch)
            var (step, u) = At(timeline.Clock);
            float grab = step == Step.Grab ? Smooth(u) : 1;
            v.Eat(mx, my, mz, heading, p.Lean, Vector3.Lerp(lCatch, lh, grab), Vector3.Lerp(rCatch, rh, grab), p.HeadPitch, p.Jaw,
                ground, sdt);
            // the rider: whole between the hands (by the torso), eased in from where it was grabbed, gone at the first bite;
            // or torn at the rip, each half in its hand until its bite
            var seam = Vector3.Lerp(v.lHand, v.rHand, 0.5f);
            riderAt = Vector3.Lerp(grabbed, seam - Vector3.up * CarryOff, grab);
            RiderFacing = v.root.rotation * Quaternion.Euler(0, 180, 0);
            bool torn = Top != null && timeline.Torn;
            riderShown = !torn && !timeline.RiderGone;
            if (Top != null)
            {
                HoldHalf(Top, topGrip, v.rHand, torn && !timeline.RiderGone);
                HoldHalf(Legs, legsGrip, v.lHand, torn && !timeline.LegsGone);
            }
            for (int i = heard; i < timeline.Cues.Count; i++) Act(timeline.Cues[i], seam, mouth, front, v.root.rotation, ground);
            if (boardFlying) Fly(ground, sdt);
            done = timeline.Done;
        }

        /// <summary>a half shown or not; shown, turned to face the monster and then moved so its grip is in the hand</summary>
        void HoldHalf(Transform half, Transform grip, Vector3 hand, bool shown)
        {
            if (half.gameObject.activeSelf != shown) half.gameObject.SetActive(shown);
            if (!shown) return;
            half.rotation = RiderFacing;
            half.position += hand - grip.position;
        }

        /// <summary>what a cue shows: the rip's snow and confetti at the seam, the board spat, the burp's cloud</summary>
        void Act(Cue cue, Vector3 seam, Vector3 mouth, Vector3 front, Quaternion facing, IGround ground)
        {
            if (cue == Cue.Pop)
            {
                puffs?.Emit(seam.ToFloat3(), PuffBurst.RipSnow);
                puffs?.Emit(seam.ToFloat3(), PuffBurst.Confetti);
            }
            else if (cue == Cue.Spit) Spit(mouth, front, facing, ground);
            else if (cue == Cue.Burp) puffs?.Emit((mouth + Vector3.forward * 0.2f).ToFloat3(), PuffBurst.Burp); // TS: three.js z - 0.2
        }

        /// <summary>the board out of the mouth: forward, up, and toward the side lower 7 m out (TS Eat.start's sideDir)</summary>
        void Spit(Vector3 mouth, Vector3 front, Quaternion facing, IGround ground)
        {
            double lx = -System.Math.Cos(heading), ly = System.Math.Sin(heading); // left of the heading (pack)
            double zl = ground.groundHeight(mx + lx * 7, my + ly * 7), zr = ground.groundHeight(mx - lx * 7, my - ly * 7);
            float s = (double.IsNaN(zl) ? double.PositiveInfinity : zl) <= (double.IsNaN(zr) ? double.PositiveInfinity : zr) ? 1 : -1;
            if (Board == null) Board = MakeBoard();
            if (BoardMaterial != null) Board.GetComponent<MeshRenderer>().sharedMaterial = BoardMaterial;
            Board.gameObject.SetActive(true);
            Board.SetPositionAndRotation(mouth, facing);
            boardV = front * ThrowOut + Vector3.up * ThrowUp + new Vector3((float)lx * s, 0, (float)ly * s) * ThrowSide;
            boardFlying = true;
        }

        /// <summary>the board's throw, tumbling end over end, then stuck in the snow nose down with a puff</summary>
        void Fly(IGround ground, float sdt)
        {
            boardV.y -= Fall * sdt;
            Board.position += boardV * sdt;
            Board.Rotate(Vector3.right, Tumble * sdt * Mathf.Rad2Deg, Space.Self);
            var (px, py, _) = WorldFrame.ToPack(Board.position);
            double g = ground.groundHeight(px, py);
            if (double.IsNaN(g)) return; // no ground loaded under it: it falls on until there is
            float gy = WorldFrame.ToUnity(px, py, g).y;
            if (Board.position.y >= gy + LandAt || boardV.y >= 0) return;
            boardFlying = false; BoardStuck = true;
            Board.position = new Vector3(Board.position.x, gy + StandAt, Board.position.z);
            float pitch = (Mathf.PI / 2 - StandLean) * Mathf.Rad2Deg;
            Board.rotation = Quaternion.Euler(0, Random.value * 360, 0) * Quaternion.Euler(pitch, 0, 0);
            puffs?.Emit(new Vector3(Board.position.x, gy + 0.1f, Board.position.z).ToFloat3(), PuffBurst.BoardLands);
        }

        Transform MakeBoard()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "spat board";
            RiderRig.Gone(go.GetComponent<BoxCollider>());
            go.transform.SetParent(parent, false);
            go.transform.localScale = BoardSize;
            return go.transform;
        }

        /// <summary>
        /// the camera high in front of the monster, looking down at it at fov 60, pushing in over the first 4 s and kept
        /// 2.5 m over the ground under it (TS Eat.cameraPose; pack metres along the monster's heading)
        /// </summary>
        public void PlaceCamera(Camera cam, IGround ground)
        {
            double push = System.Math.Min(1, Clock / 4.0);
            double back = 5.2 - 0.9 * push, up = 6.4 - 0.8 * push;
            double hx = System.Math.Sin(heading), hy = System.Math.Cos(heading);
            double cx = mx + hx * back, cy = my + hy * back;
            double g = ground.groundHeight(cx, cy);
            var at = WorldFrame.ToUnity(cx, cy, System.Math.Max(mz + up, (double.IsNaN(g) ? mz : g) + 2.5));
            cam.transform.position = at;
            cam.transform.LookAt(WorldFrame.ToUnity(mx + hx * 0.6, my + hy * 0.6, mz + 2.4));
            cam.fieldOfView = 60;
        }
    }
}
