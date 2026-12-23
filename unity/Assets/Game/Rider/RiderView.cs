using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The rider drawn from the sim state (TS world/RiderView.ts update and riderView/BodyPose, BoardFlex and Limbs): the
    /// board on the ground normal at its yaw, the body's inclination into the turn, the board rolled onto its edge about
    /// the engaged edge, the pose tables blended from the state (stance, carve and deep carve, tuck, charge, squat, air,
    /// landing, brake, crash), a physical layer on top (turn load, balance arms, the slip twist, the shoulders' lead),
    /// then FK and the boots pinned to the bindings by IK, raised until the knees and seat clear the snow and the deck.
    /// No physics of its own: everything comes from the sim's fields. Plain C#, so a still tool can drive it.
    ///
    /// The press (board flex and tip, the press pose, balance arms, the hips over the loaded end, the head kept level)
    /// is in RiderPress.cs, skating one-footed in RiderSkate.cs, the skier's skis, poles and hands in RiderSki.cs, the
    /// set-down into loose snow and the snow over the gear in RiderSnow.cs. The legs soak up mogul bumps through
    /// <see cref="Absorb"/>. In the air the flip turns the whole rider. On foot is RiderView.Foot.cs, seated on a lift
    /// RiderView.Seated.cs. First person is RiderFirstPerson.cs; the crash ragdoll is RiderRagdoll.cs (U-62).
    /// </summary>
    public sealed partial class RiderView
    {
        // ---- tuning (TS riderView/tuning.ts and world/carveLean.ts)
        /// <summary>FEAT-126: the most the rider and board roll into a turn (rad); FEAT-148: further in a hard carve</summary>
        const float LEAN_MAX = 1.05f, LEAN_HARD = 1.27f;
        /// <summary>FEAT-127: the board's roll pivots on its engaged edge, this far off centre (m)</summary>
        const float EDGE_OFF = 0.13f, EDGE_PIVOT_ROLL = 0.15f;
        /// <summary>BUG-047: the hip joint stays this far above the deck under it</summary>
        const float HIP_CLEAR = 0.2f;
        /// <summary>
        /// the knee poles' bow along the board (share of the toe-edge direction): toward each other riding, apart in a squat;
        /// the squat blends in as the pose's hips drop from SQUAT_FROM to SQUAT_FULL (m), moving them up to SQUAT_BACK (m)
        /// toward the heel edge. Taste values (Drew, Dec 15: "a hips low knees high squat", not knees bent flat together)
        /// </summary>
        const float KNEE_BOW = 0.25f, SQUAT_BOW = -0.6f, SQUAT_FROM = 0.52f, SQUAT_FULL = 0.34f, SQUAT_BACK = 0.06f;
        /// <summary>FEAT-126: lean (rad) where the deep carve pose starts blending in; all in at LEAN_MAX</summary>
        const float DEEP_FROM = 0.3f;
        /// <summary>FEAT-126: least height above the snow on a lean (m): knee joints, hip joint, wrists</summary>
        const float CLEAR_KNEE = 0.06f, CLEAR_HIP = 0.17f, CLEAR_HAND = 0.05f;
        /// <summary>FEAT-148: in a hard carve the inside hand drags on the snow from this lean, all the way by the next</summary>
        const float HAND_DRAG_FROM = 0.95f, HAND_DRAG_FULL = 1.15f, HAND_DRAG_Y = 0.02f, HAND_DRAG_OUT = 0.08f;
        /// <summary>BUG-066: the leg bones' least height over the deck (m) where they pass over the board, and the board's extent</summary>
        const float DECK_CLEAR = 0.115f, DECK_HALF_W = 0.13f + 0.05f, DECK_HALF_L = 0.8f, DECK_TOP = 0.022f;
        /// <summary>
        /// the shin's and thigh's ring radii at the shell fit (m, RiderRigClothes): a fatter fit's bones keep its extra radius
        /// off the deck too, so baggy legs hold the shell's skin clearance
        /// </summary>
        const float SHIN_R = 0.075f, THIGH_R = 0.092f;
        static readonly float[] SHIN_TS = { 0.35f, 0.55f, 0.75f, 1 }, THIGH_TS = { 0.25f, 0.5f, 0.75f };
        static readonly B[] ARM = { B.LeftArm, B.RightArm }, FORE_ARM = { B.LeftForeArm, B.RightForeArm }, HAND = { B.LeftHand, B.RightHand };
        /// <summary>BUG-056 lead / lag chain (s): the head and shoulders pose this far ahead, the hips this far, the board drawn this far behind</summary>
        public float LeadUpper { get; set; } = LeadTune.Default.Upper;
        public float LeadHips { get; set; } = LeadTune.Default.Hips;
        public float BoardLag { get; set; } = LeadTune.Default.Lag;

        /// <summary>the lead / lag chain from the -lead knobs</summary>
        public void SetLead(LeadTune t)
        {
            LeadUpper = t.Upper; LeadHips = t.Hips; BoardLag = t.Lag;
        }
        const float LEAD_BLEND = 0.2f, YAW_LEAD_CAP = 0.5f, HIP_YAW_SHARE = 0.5f, BODY_RESPONSE = 0.09f;
        /// <summary>
        /// the fastest the body's lean and the board's drawn roll may swing (rad/s), so rocking edge to edge fast sways the
        /// rider rather than snapping it; the body still crosses to the new edge before the drawn board does (the physics
        /// edge may cross first). The edge the pose is built for needs no cap: the pose blend smooths it. Taste values (Drew, Dec 15: "when you rock left right really fast, the rider almost teleports")
        /// </summary>
        const float LEAN_RATE = 8, BOARD_RATE = 5;
        /// <summary>the shoulders' counter-turn (rad) at a full spin wind-up, coiled against the spin to come. Taste value</summary>
        const float COIL_TWIST = 0.5f;
        /// <summary>BUG-034: the pelvis's share of a skier's counter-rotation (the rest is the chest)</summary>
        const float SKI_HIP_TWIST = 0.35f;
        /// <summary>how fast he comes round (1/s) from a pipe's wall to stand over the deck he is thrown out on</summary>
        const float DECK_TURN = 5;
        const float EDGE_FULL = (float)Sim.Tuning.EdgeFull;

        /// <summary>at the rider's position, turned to the board on the ground normal</summary>
        public Transform Group { get; }
        /// <summary>roll pivot at the board's engaged edge; the board and the body are both children</summary>
        public Transform Lean { get; }
        public RiderRig Rig { get; private set; }
        readonly Material[] mats;
        bool goofy;
        Discipline discipline = Discipline.Board;
        /// <summary>the pose table of the gear drawn</summary>
        PoseTable P => discipline == Discipline.Ski ? Poses.Ski : Poses.Board;
        bool Board => discipline == Discipline.Board;

        /// <summary>FEAT-139: -1 while the board and body are drawn turned round (riding switch, or goofy, not both)</summary>
        public float Facing { get; private set; } = 1;
        /// <summary>worst ankle-to-binding distance after the last solve (m); 0 means the boots are on the bindings</summary>
        public float FootGap { get; private set; }
        public float LeanAngle => leanF.x;
        /// <summary>
        /// The lead chain this frame, as the pose checks read it: the edge (share of full) the shoulders' and the hips'
        /// pose are built for, the board's drawn roll and the physics roll it follows (rad), the shoulders' yaw lead and
        /// the drawn board yaw (rad)
        /// </summary>
        public float EdgeUpper => edgeUpperF.x;
        public float EdgeHips => edgeHipsF.x;
        public float BoardRollDrawn => rollF.x;
        public float PhysRoll { get; private set; }
        public float YawLead => yawLeadF.x;
        public float DrawnYaw => yawF.x;
        /// <summary>the blended pose before FK (read only: the view writes it every frame)</summary>
        public Pose BlendedPose => pose;
        /// <summary>the drawn pose's ease toward the target, with the table switches inertialized</summary>
        public PoseBlend Blend { get; } = new PoseBlend(Poses.Board.neutral);
        Pose pose => Blend.Current;

        readonly Follow rollF = new Follow(), yawF = new Follow(), leanF = new Follow(), yawLeadF = new Follow(), edgeUpperF = new Follow(), edgeHipsF = new Follow();
        bool prevGround = true, visLive, restarted = true;
        float twist, breathT;
        Quaternion baseQ = Quaternion.identity;
        readonly Pose target = new Pose(), hipsTarget = new Pose();
        /// <summary>FEAT-046 (U-62): the crash tumble and the blend back from it</summary>
        public RiderRagdoll Tumble { get; } = new RiderRagdoll();
        /// <summary>false: a crash is drawn as the crash pose, not a tumble (a body with no ground of its own, as the ghost)</summary>
        public bool Ragdoll { get; set; } = true;
        /// <summary>the mogul field the legs and the chase camera soak up; null (ghosts, stills) for none</summary>
        public Sim.IBumpGround Bumps { get; set; }
        /// <summary>the bump absorb the legs ride and the chase camera follows</summary>
        public Sim.BumpAbsorb Absorb { get; } = new Sim.BumpAbsorb();
        /// <summary>this frame's hips offset from the absorb (m, + up); 0 on foot</summary>
        float absorbHips;

        /// <summary>the player's rider: the default outfit, which the snow covers in loose snow</summary>
        public RiderView(Transform parent) : this(parent, RiderRig.DefaultMaterials(RiderRig.SNOW_TEMPLATE)) { }

        /// <summary>
        /// drawn in <paramref name="materials"/> (RiderRig's M order), which the view then owns; only materials on the
        /// RiderSnow shader take the snow cover
        /// </summary>
        public RiderView(Transform parent, Material[] materials)
        {
            Group = new GameObject("rider").transform;
            Group.SetParent(parent, false);
            Lean = new GameObject("rider Lean").transform;
            Lean.SetParent(Group, false);
            mats = materials;
            skin = mats[(int)RiderRig.M.Skin].GetColor("_BaseColor");
            snowCovered = mats.Length > 0 && mats[0].shader.name == RiderRig.SNOW_SHADER;
            Rig = new RiderRig(Lean, mats, goofy, discipline);
        }

        /// <summary>
        /// The gear the sim rider rides: snowboard or skis, and FEAT-139's regular or goofy (the board turned round; skis have
        /// no stance). A change rebuilds the rig in the same materials and starts the pose afresh, as TS rebuild().
        /// </summary>
        void SetGear(bool g, Discipline d)
        {
            bool rebuild = d != discipline || (g != goofy && d == Discipline.Board);
            goofy = g; discipline = d;
            if (rebuild) Rebuild(Rig.Look);
        }

        /// <summary>
        /// the pieces this rider wears (Settings > Rider > Outfit); the rig is rebuilt only when they change, and a
        /// balaclava's colour alone only paints it
        /// </summary>
        public void SetLook(RiderLook look)
        {
            look ??= RiderLook.Default;
            bool tint = look.FaceTint != faceTint;
            if (tint)
            {
                faceTint = look.FaceTint;
                mats[(int)RiderRig.M.Skin].SetColor("_BaseColor", faceTint is int c ? Rgb(c) : skin);
            }
            if (!Rig.Look.Equals(look)) Rebuild(look);
            else if (tint) RiderKit.Paint(mats, Rig.worn);
        }

        /// <summary>the face's own colour, for when the balaclava comes off, and the tint it has on now</summary>
        readonly Color skin;
        int? faceTint;

        static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        /// <summary>
        /// a new rig for the gear and `look`, in the same materials, starting afresh (TS rebuild()): the pose from the
        /// table's neutral, the press flat, no tumble (its bind directions were the old bones'), no absorb
        /// </summary>
        void Rebuild(RiderLook look)
        {
            Rig.Destroy();
            Rig = new RiderRig(Lean, mats, goofy, discipline, look);
            Blend.Reset(P.neutral);
            ShowFirstPerson();
            ResetPress();
            Tumble.Reset();
            Absorb.Reset();
            ResetArms();
            ResetLanding();
            skatePh = -1;
            visLive = false;
            clothFresh = true;
        }

        /// <summary>the outfit's colours on this rider (TS RiderView.setOutfit; RiderRig.SetOutfit)</summary>
        public void SetOutfit(string jacket, string pants, string helmet, string board, string gloves)
        {
            RiderRig.SetOutfit(mats, jacket, pants, helmet, board, gloves);
            RiderKit.Paint(mats, Rig.worn);
        }

        /// <summary>the goggles' colour, the lens worn as it looks from outside (0xRRGGBB, Lenses.Swatch; TS RiderView.setLens)</summary>
        public void SetLens(int rgb)
        {
            mats[(int)RiderRig.M.Goggles].SetColor("_BaseColor", Rgb(rgb));
            RiderKit.Paint(mats, Rig.worn);
        }

        /// <summary>destroy the rider's objects, meshes and materials</summary>
        public void Destroy()
        {
            Rig.Destroy();
            RiderRig.Gone(Group.gameObject);
            foreach (var m in mats) RiderRig.Gone(m);
        }

        /// <summary>
        /// one frame: the sim's state (its render pose applied), the frame's dt and the tuck and grab inputs;
        /// <paramref name="seated"/> on a chair or in a gondola (RiderView.Seated.cs)
        /// </summary>
        public void Update(SimRider r, float dt, bool tuck, bool grab, bool seated = false)
        {
            Draw(r, dt, tuck, grab, seated);
            Rig.DriveCorrectives(); // last: after the pose, the IK, the ragdoll and the cloth
            if (!fitWind) return;
            Rig.FitBillow(); // on the mesh as drawn, its shape keys and all
            fitWind = false;
        }

        void Draw(SimRider r, float dt, bool tuck, bool grab, bool seated)
        {
            SetGear(r.Goofy, r.Discipline);
            LandingKick(r, !visLive);
            ShowBoard();
            this.seated = seated;
            // FEAT-139: a snowboard is drawn turned round riding switch or goofy (not both); skis and the chair never are
            Facing = Board && !seated && r.Switch != r.Goofy ? -1 : 1;
            if (DrawOnFoot(r, dt, seated)) { PinCloth(); return; }
            // on foot with no ground to walk on (no gait) the board sits at the sim's height
            bool strapped = r.FootU <= 0;
            if (strapped || Bumps == null) Absorb.Update(seated ? null : Bumps, r, dt);
            absorbHips = strapped ? (float)Absorb.Hips : 0;
            Group.position = WorldFrame.ToUnity(r.X, r.Y, r.Z + (strapped ? Absorb.BoardOff : 0));
            // ---- orientation: the board along its yaw, up along the ground normal (toward world up in the air)
            float yaw = seated ? (float)r.Heading : (float)r.BoardYaw + (Facing < 0 ? Mathf.PI : 0);
            // BUG-056: the board as drawn follows the physics yaw BoardLag behind, so the body (posed ahead) turns first.
            // Landings, crashes, the chair and a jump in state snap it.
            bool snap = !visLive || seated || r.Crashed > 0 || (r.OnGround && !prevGround) || Mathf.Abs(Wrap(yaw - yawF.x)) > 1;
            prevGround = r.OnGround; visLive = true;
            if (snap) yawF.Snap(yaw); else yawF.To(yawF.x + Wrap(yaw - yawF.x), BoardLag, dt);
            var n = WorldFrame.Dir(r.Normal);
            // out of a pipe's wall he stays square to it, as he comes back to it; the sim gives its normal
            if (!r.OnGround && r.Pipe.Air == null) n = Vector3.Lerp(n, Vector3.up, 0.7f).normalized;
            var f = new Vector3(Mathf.Sin(yawF.x), 0, Mathf.Cos(yawF.x));
            f = (f - n * Vector3.Dot(f, n)).normalized;
            var q = Quaternion.LookRotation(f, n);
            if (restarted) { baseQ = q; restarted = false; }
            else if (r.Pipe.Air != null && (r.Pipe.Decked || r.Pipe.DroppedIn)) baseQ = Quaternion.Slerp(baseQ, q, Ease(DECK_TURN, dt));
            else baseQ = Quaternion.Slerp(baseQ, q, Ease(30, dt)); // only smooths the ground normal; the yaw lag is the follow above
            Group.rotation = baseQ;
            SetDown(r, dt, seated, n, f);
            AirFlip(r);
            bool live = Incline(r, dt);
            float pv = BoardRoll(r, dt, snap, live);
            Blow(r); // the clothes keep flapping through a crash
            // FEAT-046: a crash is a ragdoll tumble pulled along the sim's slide, so the rider gets up where the sim is;
            // then it blends back to the animated pose (RiderRagdoll.Recover, the end of Settle)
            if (r.Crashed > 0 && Ragdoll && !seated)
            {
                if (!Tumble.active) Tumble.Start(Rig, r);
                Tumble.Update(Rig, r, dt);
                return;
            }
            if (Tumble.active)
            {
                // the bones ease back from the ragdoll in Recover; the pose eases on from where it was before the crash
                Tumble.Stop(Rig);
                Blend.Clear();
                ResetLanding();
                CalmClothes();
            }
            float roll = BlendPose(r, dt, tuck, grab);
            bool free = !seated && r.Crashed <= 0;
            var branch = r.Crashed > 0 ? PoseBranch.Crash : !r.OnGround ? PoseBranch.Air : PoseBranch.Snow;
            BodyLayer(r, dt, free, yaw, roll, branch);
            Settle(r, dt, tuck, grab, free, pv);
            PinCloth();
        }

        /// <summary>
        /// The body's inclination into the turn (followed at body speed): lean until the lateral load balances gravity,
        /// capped (FEAT-126); while braking, back into the hill onto the trailing edge. BUG-056: while the steer moves the
        /// edge, it leans for the edge LeadHips from now, so the hips cross the board first. True when live on the snow.
        /// </summary>
        bool Incline(SimRider r, float dt)
        {
            float brakeG = Facing * (float)(r.BrakeSide * r.BrakeAcc / 9.81);
            float latG = Facing * (float)(r.LateralG * (1 - r.BrakeAmt)) + brakeG;
            bool live = r.OnGround && !seated && r.Crashed <= 0;
            float edgeAhead = live ? (float)(r.PredictEdge(LeadHips) - r.Edge) : 0;
            float k = Mathf.Min(1, Mathf.Abs(edgeAhead) / LEAD_BLEND) * (1 - (float)r.BrakeAmt);
            float leanMax = LEAN_MAX + (LEAN_HARD - LEAN_MAX) * (live ? (float)r.HardCarve : 0);
            float measured = Mathf.Clamp(Mathf.Atan(latG), -leanMax, leanMax);
            float ahead = Facing * (float)r.PredictIncline(LeadHips);
            float phi = r.OnGround && !seated ? Mathf.Clamp(measured + (ahead - measured) * k, -leanMax, leanMax) : 0;
            // on a rail the weight shows over the side it is tipping to
            Grind.Weight(r, out double railAcross, out _);
            if (live) phi += Facing * (float)railAcross * RailLean;
            // a NaN in the sim (the prediction reads the velocity) stands the rider up rather than reaching the transforms
            leanF.Spring(float.IsFinite(phi) ? phi : 0, BODY_RESPONSE, dt, LEAN_RATE);
            return live;
        }

        /// <summary>
        /// FEAT-127: the board rolls onto the sim's edge (the brake's cut while braking), further than the body: the knees
        /// and hips make up the difference. Drawn BoardLag behind, never further onto the edge than the physics. Board and
        /// rider roll together about the engaged edge, then the board on by the rest. Returns the pivot's offset (m).
        /// </summary>
        float BoardRoll(SimRider r, float dt, bool snap, bool live)
        {
            float bk = r.BrakeSide != 0 ? (float)r.BrakeAmt : 0;
            float rollT = live ? Facing * (float)(r.Edge * (1 - bk) + r.BrakeSide * r.BrakePsi * bk) : 0;
            PhysRoll = rollT;
            if (snap) rollF.Snap(rollT); else rollF.Spring(rollT, BoardLag, dt, BOARD_RATE);
            if (live && rollF.x * rollT >= 0 && Mathf.Abs(rollF.x) > Mathf.Abs(rollT)) rollF.To(rollT, BoardLag / 4, dt);
            float pv = EDGE_OFF * Mathf.Clamp(rollF.x / EDGE_PIVOT_ROLL, -1, 1);
            float ex = rollF.x - LeanAngle;
            Lean.localPosition = V(pv, 0, Board ? SlideAlong(r, dt) : 0);
            Lean.localRotation = Euler(0, 0, -LeanAngle);
            if (Board)
            {
                Rig.board.localPosition = V(-pv * Mathf.Cos(ex), pv * Mathf.Sin(ex), 0);
                Rig.board.localRotation = Euler(0, 0, -ex);
                FlexBoard(r, dt, ex);
            }
            else SkiRoll(r, ex, pv);
            return pv;
        }

        /// <summary>
        /// The riding pose on the snow for an edge (share of full, the brake side while braking) and a press lean (the
        /// rig's frame), into `t`. Returns the press's pelvis roll (rad), which the head takes back out.
        /// </summary>
        float RidingPose(Pose t, SimRider r, bool tuck, float b, float edge, float pressLean)
        {
            var P = this.P;
            if (edge > 0) t.LerpTo(P.carveToe, Mathf.Min(1, edge * 1.2f)); else if (edge < 0) t.LerpTo(P.carveHeel, Mathf.Min(1, -edge * 1.2f));
            // FEAT-126: the harder the lean, the lower and more bent: a full-lean carve drops into the deep pose
            float deep = Smooth(DEEP_FROM, LEAN_MAX, Mathf.Abs(LeanAngle)) * (1 - b);
            if (deep > 0) t.LerpTo(LeanAngle > 0 ? P.carveToeDeep : P.carveHeelDeep, deep);
            if (tuck) t.LerpTo(P.tuck, 0.85f);
            if (r.JumpCharge > 0) t.LerpTo(P.crouch, Mathf.Min(1, (float)r.JumpCharge));
            // FEAT-111: deeper than tuck or charge; BUG-066: not in a hard carve (the same key)
            float squat = (float)(r.Squat * (1 - r.HardCarve));
            if (squat > 0) t.LerpTo(P.squat, squat);
            // FEAT-125: a press leans the upper body over the loaded end with the arms up to balance; BUG-047: no extra
            // drop when already squatting or charged
            float roll = 0;
            if (Mathf.Abs(pressLean) > 0.01f)
            {
                if (Board) roll = PressPose(t, r, pressLean);
                else t.torso.x += 0.3f * pressLean;
                t.hipsY -= 0.06f * Mathf.Abs(pressLean) * (1 - Mathf.Min(1, Mathf.Max((float)r.Squat, (float)r.JumpCharge)));
            }
            // a slide's board is across the rail, so tipping off it rolls the pelvis over an end, as a press's balance does
            Grind.Weight(r, out _, out double railAlong);
            float railRoll = Board ? BAL_ROLL * Facing * (float)railAlong : 0;
            t.hipsRot.z += railRoll; roll += railRoll;
            SkatePose(t, r);
            if (r.LandingShock > 0)
            {
                // the land pose turns the torso, arms and head; the hips' dip is the knee spring (RiderLanding.cs)
                float hy = t.hipsY;
                t.LerpTo(P.land, ShockWeight(r.LandingShock));
                t.hipsY = hy;
            }
            // knees bent and hips low in proportion to how hard the brake's edge bites
            float bite = b * Mathf.Min(1, (float)r.BrakeAcc / 8);
            if (bite > 0) { t.LerpTo(P.crouch, 0.45f * bite); t.hipsY -= 0.05f * bite; }
            return roll;
        }

        /// <summary>The pose blend from the rider state into `target`. Returns the press's pelvis roll (rad).</summary>
        float BlendPose(SimRider r, float dt, bool tuck, bool grab)
        {
            var t = target.Copy(P.neutral);
            float roll = 0;
            if (seated) t.LerpTo(SeatedPose, 1);
            else if (r.Crashed > 0) t.LerpTo(P.crash, 1); // only without the ragdoll (Ragdoll off)
            else if (!r.OnGround)
            {
                t.LerpTo(grab ? P.grab : P.air, 1);
                if (r.Squat > 0) t.LerpTo(P.squat, 0.7f * (float)r.Squat);
                if (Mathf.Abs((float)r.FlipRate) > 1) t.LerpTo(P.tuck, Mathf.Min(0.85f, Mathf.Abs((float)r.FlipRate) / 10)); // FEAT-110: balled up mid-flip
            }
            else
            {
                // BUG-056: built for where the rider is going: the head, shoulders and arms for the edge LeadUpper ahead,
                // the pelvis and legs for LeadHips ahead
                float b = r.BrakeSide != 0 ? (float)r.BrakeAmt : 0;
                float EdgeFor(float lead) =>
                    Mathf.Clamp(Facing * (float)(r.PredictEdge(lead) / EDGE_FULL * (1 - b) + r.BrakeSide * b), -1, 1);
                edgeUpperF.Spring(EdgeFor(LeadUpper), BODY_RESPONSE, dt);
                edgeHipsF.Spring(EdgeFor(LeadHips), BODY_RESPONSE, dt);
                roll = RidingPose(t, r, tuck, b, edgeUpperF.x, Facing * (float)r.PredictLean(LeadUpper));
                var h = hipsTarget.Copy(P.neutral);
                RidingPose(h, r, tuck, b, edgeHipsF.x, Facing * (float)r.PredictLean(LeadHips));
                t.hipsY = h.hipsY; t.hipsRot = h.hipsRot; t.lHip = h.lHip; t.rHip = h.rHip; t.lKnee = h.lKnee; t.rKnee = h.rKnee;
            }
            // FEAT-139: drawn turned round, the rider looks the other way along the board, where they are going
            if (Facing < 0 && r.Crashed <= 0) { t.torso.y = -t.torso.y; t.head.y = -t.head.y; }
            return roll;
        }

        /// <summary>The physical layer on top of the pose (turn load, balance arms, the slip twist, the shoulders' lead), eased into `pose`</summary>
        void BodyLayer(SimRider r, float dt, bool free, float yaw, float roll, PoseBranch branch)
        {
            var t = target;
            if (free)
            {
                float g = Mathf.Min(1, Mathf.Abs((float)r.LateralG));
                if (r.OnGround) t.hipsY -= 0.07f * g; // turn load compresses the legs
                // arms out for balance with the load and in the air, capped at 80 degrees
                float bal = 0.2f * g + (r.OnGround ? 0 : 0.15f), cap = 80 * D2R;
                t.lShoulder.z = Mathf.Max(Mathf.Min(t.lShoulder.z, -cap), t.lShoulder.z - bal);
                t.rShoulder.z = Mathf.Min(Mathf.Max(t.rShoulder.z, cap), t.rShoulder.z + bal);
                // the upper body keeps facing the travel when the board slips sideways (a skid, or a hockey stop where the board
                // is across and the shoulders stay down the hill)
                float slip = 0;
                if (r.OnGround && r.Speed > 2)
                {
                    slip = Wrap(Mathf.Atan2((float)r.Vx, (float)r.Vy) - yaw);
                    float a = Mathf.Abs(slip);
                    // backwards: a snowboard takes no twist; skis hold the cap past 90 deg and fade to none by 135 deg
                    // (really backwards), so an overshooting hockey stop does not pop the chest back
                    if (a > Mathf.PI / 2)
                        slip = Board ? 0 : Mathf.Sign(slip) * (Mathf.PI / 2) * Mathf.Max(0, 1 - (a - Mathf.PI / 2) / (Mathf.PI / 4));
                }
                // BUG-034: a skier's hockey stop keeps the chest square to the fall line with the skis 84 deg across, so skis take
                // the full slip (to 90 deg); the snowboarder keeps 70 % up to 60 deg on top of the side-on stance
                float k = Board ? 0.7f : 1, twistCap = Board ? 1.05f : Mathf.PI / 2;
                twist += (Mathf.Clamp(-slip * k, -twistCap, twistCap) - twist) * Ease(6, dt);
            }
            else twist -= twist * Ease(6, dt);
            // BUG-056: the shoulders turn into the turn ahead of the drawn board (not through a brake's swing)
            float ahead = free && r.OnGround ? Wrap(yaw - yawF.x) * (1 - (float)r.BrakeAmt) + (float)r.TurnRate * LeadUpper : 0;
            yawLeadF.To(Mathf.Clamp(ahead, -YAW_LEAD_CAP, YAW_LEAD_CAP), BODY_RESPONSE, dt);
            // the skier splits the twist and the lead between the pelvis and the chest (SKI_HIP_TWIST); the snowboarder's twist
            // is all in the chest
            float hipShare = Board ? 0 : SKI_HIP_TWIST, hipYaw = Board ? HIP_YAW_SHARE : SKI_HIP_TWIST;
            t.hipsRot.y += twist * hipShare - yawLeadF.x * hipYaw;
            t.torso.y += twist * (1 - hipShare) - yawLeadF.x * (1 - hipYaw);
            // the spin's wind-up shows as the shoulders coiled the other way, as the charge's crouch shows the pop's
            if (free && r.OnGround) t.torso.y += COIL_TWIST * (float)r.SpinCharge;
            FirstPersonArms(t);
            Blend.Step(t, branch, Facing, r.Crashed > 0 ? 6 : 10, dt);
            pressRoll += (roll - pressRoll) * Ease(10, dt);
        }

        /// <summary>FK from the blended pose: pelvis, spine, head and arms. Leg angles only stand when seated.</summary>
        void ApplyFK(Pose p, float xOff, float zOff, float yOff = 0)
        {
            Rig[B.Hips].localPosition = V(xOff, p.hipsY + yOff, zOff);
            // pitch: positive bends toward the face, and three.js +x tips +y toward the back, so pitches are negated. The
            // waist bend spreads over three spine bones.
            Rig[B.Hips].localRotation = Euler(-p.hipsRot.x, p.hipsRot.y, p.hipsRot.z, true);
            Rig[B.Spine].localRotation = Euler(-p.torso.x * 0.4f, p.torso.y * 0.4f, p.torso.z * 0.4f);
            Rig[B.Spine1].localRotation = Euler(-p.torso.x * 0.3f, p.torso.y * 0.3f, p.torso.z * 0.3f);
            Rig[B.Spine2].localRotation = Euler(-p.torso.x * 0.3f, p.torso.y * 0.3f, p.torso.z * 0.3f);
            Rig[B.Neck].localRotation = Euler(-p.head.x * 0.4f, p.head.y * 0.4f, p.head.z * 0.4f);
            Rig[B.Head].localRotation = Euler(-p.head.x * 0.6f, p.head.y * 0.6f, p.head.z * 0.6f);
            Rig[B.LeftArm].localRotation = Euler(p.lShoulder);
            Rig[B.RightArm].localRotation = Euler(p.rShoulder);
            Rig[B.LeftForeArm].localRotation = Euler(p.lElbow * D2R, 0, 0);
            Rig[B.RightForeArm].localRotation = Euler(p.rElbow * D2R, 0, 0);
            Rig[B.LeftUpLeg].localRotation = Euler(p.lHip);
            Rig[B.RightUpLeg].localRotation = Euler(p.rHip);
            Rig[B.LeftLeg].localRotation = Euler(-p.lKnee * D2R, 0, 0);
            Rig[B.RightLeg].localRotation = Euler(-p.rKnee * D2R, 0, 0);
            Rig[B.LeftFoot].localRotation = Euler(-p.lHip.x + p.lKnee * D2R, 0, 0);
            Rig[B.RightFoot].localRotation = Euler(-p.rHip.x + p.rKnee * D2R, 0, 0);
        }

        /// <summary>height of a bone above the snow under the board (the group's y = 0 plane)</summary>
        float SnowHeight(B b) => Group.InverseTransformPoint(Rig[b].position).y;

        /// <summary>FEAT-126: how far the hips must rise for the knees and the seat to clear the snow</summary>
        float SnowDeficit()
        {
            float knee = CLEAR_KNEE - Mathf.Min(SnowHeight(B.LeftLeg), SnowHeight(B.RightLeg));
            return Mathf.Max(0, Mathf.Max(CLEAR_HIP - SnowHeight(B.Hips), 2 * knee));
        }

        /// <summary>BUG-066: how far the hips must rise for the shins, knees and thighs to clear the deck, tested in the board's frame</summary>
        float DeckDeficit()
        {
            float need = 0;
            var bd = Rig.board;
            float thighPad = THIGH_R * Mathf.Max(0, Rig.Look.Fit.Thigh - 1);
            for (int s = 0; s < 2; s++)
            {
                Vector3 a = bd.InverseTransformPoint(Rig[RiderIK.Foot[s]].position),
                    k = bd.InverseTransformPoint(Rig[RiderIK.Leg[s]].position),
                    h = bd.InverseTransformPoint(Rig[RiderIK.UpLeg[s]].position);
                DeckNeed(a, k, SHIN_TS, ShinPad, ref need); DeckNeed(k, h, THIGH_TS, thighPad, ref need);
            }
            return need;
        }

        /// <summary>the shin's extra clearance (m) for the fit's fatter legs; none for the shell's or a slimmer fit</summary>
        float ShinPad => SHIN_R * Mathf.Max(0, Rig.Look.Fit.Shin - 1);

        /// <summary>raise `need` to what the points at `ts` along p to q need to clear the deck (those over the board only)</summary>
        void DeckNeed(Vector3 p, Vector3 q, float[] ts, float pad, ref float need)
        {
            foreach (float t in ts) need = Mathf.Max(need, UnderDeck(Vector3.Lerp(p, q, t), pad));
        }

        /// <summary>how far a point (board frame) sits under the deck clearance plus `pad`, on the bend; 0 or less off the board</summary>
        float UnderDeck(Vector3 x, float pad) => Mathf.Abs(x.x) > DECK_HALF_W || Mathf.Abs(x.z) > DECK_HALF_L
            ? 0 : Rig.flex.DeckY(-x.z) + DECK_TOP + DECK_CLEAR + pad - x.y; // the bend is in three.js z

        /// <summary>FEAT-126 / FEAT-148: a hand that would dip into the snow rests on it; in a hard carve the inside hand drags</summary>
        void HandsAboveSnow(float hard)
        {
            var chestQ = Rig[B.Spine2].rotation;
            float drag = hard * Smooth(HAND_DRAG_FROM, HAND_DRAG_FULL, Mathf.Abs(LeanAngle));
            int inside = SnowHeight(B.LeftHand) < SnowHeight(B.RightHand) ? -1 : 1;
            for (int i = 0; i < 2; i++)
            {
                int s = 2 * i - 1;
                B up = ARM[i], lo = FORE_ARM[i], end = HAND[i];
                var local = Group.InverseTransformPoint(Rig[end].position);
                float w = s == inside ? drag : 0;
                if (local.y >= CLEAR_HAND && w <= 0) continue;
                float y0 = Mathf.Max(CLEAR_HAND, local.y);
                local.y = y0 + (HAND_DRAG_Y - y0) * w;
                local.x += Mathf.Sign(LeanAngle) * HAND_DRAG_OUT * w;
                // elbows out and back, as when holding the gear
                RiderIK.TwoBoneArm(Rig[up], Rig[lo], Rig[end], Group.TransformPoint(local), chestQ * V(s * 0.7f, -1, 0.4f));
            }
        }

        /// <summary>
        /// After the pose: idle breathing, the arms at rest and the balance arms, the hips over a press and above the deck, FK, the boots
        /// pinned to the bindings (raised clear of the snow and the deck), the clothes swung on their chains, the head kept
        /// level, the hands above the snow.
        /// The breathing, knee spring and arm offsets go on before FK and come back off after.
        /// </summary>
        void Settle(SimRider r, float dt, bool tuck, bool grab, bool free, float pv)
        {
            // BUG-147: on the view's own clock, so a still draws the same breath every run
            float now = breathT += dt;
            var p = pose;
            float hy = p.hipsY, tx = p.torso.x;
            Vector3 ls = p.lShoulder, rs = p.rShoulder;
            float le = p.lElbow, re = p.rElbow;
            p.hipsY += Mathf.Sin(now * 2.1f) * 0.004f + knee.Step(dt); p.torso.x += Mathf.Sin(now * 1.3f) * 0.015f;
            float hipZ = 0, knees = 0;
            RestArms(p, r, dt, free, tuck, grab);
            if (Board) BalanceArms(r, dt, free);
            if (Board && !seated)
            {
                // BUG-047: the hips sit over the loaded end and never below the deck under them
                hipZ = HipsAlong(r, dt, free);
                float floor = HipFloor(hipZ);
                p.hipsY = Mathf.Max(p.hipsY, floor);
                // the knees soak up the mogul bumps, never through the deck (TS gives the skier's knees neither)
                knees = free ? Mathf.Max(floor - p.hipsY, absorbHips) : 0;
            }
            // a deep crouch is a squat: the hips sit back toward the heel edge as they drop
            float squat = Board && free ? Smooth(SQUAT_FROM, SQUAT_FULL, p.hipsY) : 0;
            var back = Rig[B.Hips].parent.InverseTransformDirection(Lean.rotation * Vector3.left) * (SQUAT_BACK * squat);
            ApplyFK(p, -pv, hipZ, knees);
            Rig[B.Hips].localPosition += back;
            bool nearSnow = free && r.OnGround && Mathf.Abs(LeanAngle) > DEEP_FROM;
            // knees point where the pelvis faces (the toe edge, or a skier's tips), a snowboarder's bowed a little toward each
            // other, opening apart over each foot's end of the board as a crouch deepens into a squat, so the knees stay high
            // and clear of each other; FEAT-126: on a deep toeside lean both drive toward the nose instead, parallel to the snow
            var fwd = Rig[B.Hips].rotation * Vector3.forward;
            var nose = Lean.rotation * Vector3.forward;
            float bow = Board ? Mathf.Lerp(KNEE_BOW, SQUAT_BOW, squat) : 0;
            float toeIn = Board && LeanAngle > 0 ? 2.5f * Smooth(DEEP_FROM, LEAN_MAX, LeanAngle) : 0;
            Vector3 lp = fwd + nose * (toeIn - bow), rp = fwd + nose * (toeIn + bow);
            bool press = Board && free, deckCheck = Board && free && r.OnGround;
            if (press) PressLegs(r);
            FootGap = FeetOnGear(lp, rp);
            if (nearSnow || deckCheck)
                for (int it = 0; it < 4; it++)
                {
                    // a knee sits about halfway between the hips and the boot, so it rises about half as far
                    float snow = nearSnow ? SnowDeficit() / Mathf.Max(0.4f, Mathf.Cos(LeanAngle)) : 0;
                    float lift = Mathf.Max(snow, deckCheck ? DeckDeficit() : 0);
                    if (lift < 0.003f) break;
                    p.hipsY += lift;
                    ApplyFK(p, -pv, hipZ);
                    Rig[B.Hips].localPosition += back;
                    if (press) PressLegs(r);
                    FootGap = RiderIK.PinFeet(Rig, lp, rp);
                }
            if (press) SkateLegs(r, lp, rp); // BUG-054: the back boot out on the snow
            BackHands();
            p.hipsY = hy; p.torso.x = tx;
            p.lShoulder = ls; p.rShoulder = rs; p.lElbow = le; p.rElbow = re;
            SwingClothes(r, dt, deckCheck);
            HeadLevel();
            LevelHead(r, dt, free);
            if (!Board) SkiHands(r, tuck, free);
            if (nearSnow) HandsAboveSnow((float)r.HardCarve);
            Tumble.Recover(Rig, dt);
        }
    }
}
