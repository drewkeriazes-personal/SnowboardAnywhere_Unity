using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Pose = SnowboardAnywhere.Game.RiderBody.Pose;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>a crowd mesh's submeshes: what everybody has on, then the pieces only some do</summary>
    public enum PersonPiece { Body, Helmet, Beanie, Gloves, Mitts }

    /// <summary>
    /// FEAT-307 (U-63): the static people's meshes, a port of TS world/people/models.ts. Each person is posed once on the
    /// rider's own rig (U-61's RiderRig: the same skinned body, and for a skier its skis and poles) and baked into one
    /// plain mesh, so a pair of skiers or a sitting snowboarder is one renderer and nothing is animated. TS bakes the
    /// outfit into vertex colours under one material; here one material's texture has a row for each outfit on each kind of person
    /// (<see cref="Wardrobe"/>) and a column for each part, and the mesh's uv picks from it. The crowd's are baked in row 0 with
    /// every head and hand piece, and each instance adds its own row (OutdoorLit's _PaletteRow), so one mesh serves everybody.
    /// Frames (three.js, as TS, mirrored through RigMath): a skier's origin is the snow under the middle of the skis,
    /// facing -z (the tips); a sitter's is the snow under the seat, facing +x (downhill), the board along z below it.
    /// </summary>
    public sealed class PeopleBake
    {
        static Vector3 E(float x, float y, float z) => new Vector3(x, y, z) * D2R;

        /// <summary>standing still on skis, chatting: nearly upright, poles planted beside the boots</summary>
        static readonly Pose CHAT = new Pose { hipsY = 1.03f, hipsRot = E(2, 0, 0), torso = E(5, 0, 0), head = E(-3, 0, 0), lShoulder = E(18, 0, -12), rShoulder = E(18, 0, 12), lElbow = 40, rElbow = 40, lHip = E(10, 0, -2), rHip = E(10, 0, 2), lKnee = 15, rKnee = 15 };
        /// <summary>sitting on the snow above the board, facing downhill, forearms on the knees</summary>
        static readonly Pose SIT = new Pose { hipsY = 0.16f, hipsRot = E(-8, -90, 0), torso = E(22, 0, 0), head = E(-14, 0, 0), lShoulder = E(40, 0, -10), rShoulder = E(40, 0, 10), lElbow = 60, rElbow = 60, lHip = E(80, 0, -8), rHip = E(80, 0, 8), lKnee = 100, rKnee = 100 };

        /// <summary>one rig per discipline and pair of head and hand pieces, reused for every bake (only its pose changes)</summary>
        sealed class Kit
        {
            public Transform root;
            public RiderRig rig;
            public Keep keep;
            /// <summary>the board's (or skis') place on the rig as built, which a sitter's bake moves</summary>
            public Vector3 boardRest;
        }

        /// <summary>what of a kit goes into the bake: all of it in one; all of it by piece; its head and hand pieces only</summary>
        enum Keep { Person, Pieces, Spares }

        readonly Dictionary<(bool skis, HeadPiece, HandPiece), Kit> kits = new Dictionary<(bool, HeadPiece, HandPiece), Kit>();
        /// <summary>every kit's materials: they tell a mesh's parts apart, and are never drawn</summary>
        readonly Material[] slots = RiderRig.DefaultMaterials();
        readonly Transform parent;
        readonly Texture2D palette = Palette();

        /// <summary>what everybody baked draws with, an instance's row on top (<see cref="Wardrobe.Row"/>)</summary>
        public readonly Material Material;

        // the bake being built: by piece, its vertices, where each one's colour is, and its triangles
        readonly (List<Vector3> v, List<Vector2> uv, List<int> t)[] bake =
            System.Array.ConvertAll(new int[Pieces], _ => (new List<Vector3>(), new List<Vector2>(), new List<int>()));
        /// <summary>the vertices made twice where a sleeve meets the jacket, which shade as one</summary>
        readonly List<(int, int)> seams = new List<(int, int)>();
        /// <summary>the wardrobe row being baked</summary>
        int row;
        readonly List<Vector3> scratch = new List<Vector3>();
        readonly List<BoneWeight> weights = new List<BoneWeight>();
        readonly List<int> tris = new List<int>();

        /// <summary>`parent` holds the hidden kits</summary>
        public PeopleBake(Transform parent)
        {
            this.parent = parent;
            // a build has the instanced variants because RiderLit.mat asks for them
            Material = new Material(Resources.Load<Material>("RiderLit")) { name = "people", enableInstancing = true };
            Material.SetTexture("_BaseMap", palette);
            Material.SetColor("_BaseColor", Color.white);
            Material.SetFloat("_ClearCoatSmoothness", 1); // each part's smoothness is in the palette
            Material.SetFloat("_Metallic", 0);
        }

        const int Pieces = (int)PersonPiece.Mitts + 1, Parts = (int)PersonPart.Gear + 1;
        /// <summary>a sleeve begins where the arm carries this much of the jacket</summary>
        const float SleeveFrom = 0.5f;

        /// <summary>every row's colours, a texel a part, and each part's smoothness in the alpha</summary>
        static Texture2D Palette()
        {
            var t = new Texture2D(Parts, Wardrobe.Rows, TextureFormat.RGBA32, false)
                { name = "people palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < t.height; y++)
                for (int x = 0; x < Parts; x++)
                {
                    ColorUtility.TryParseHtmlString(Wardrobe.Colour(y, (PersonPart)x), out var c);
                    c.a = (float)Wardrobe.Gloss(y, (PersonPart)x);
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, false);
            return t;
        }

        /// <summary>the middle of `part`'s texel in `row`</summary>
        public static Vector2 Texel(PersonPart part, int row) => new Vector2(((int)part + 0.5f) / Parts, (row + 0.5f) / Wardrobe.Rows);

        RiderModel model;

        /// <summary>
        /// the body people are baked with (Settings > Rider model): a modelled round's far mesh (Rider_LOD1) where it has
        /// one; a change applies to the people baked after it
        /// </summary>
        public RiderModel Model
        {
            get => model;
            set
            {
                if (value == model) return;
                model = value;
                DestroyKits();
            }
        }

        Kit Get(bool skis, HeadPiece head, HandPiece hands)
        {
            if (kits.TryGetValue((skis, head, hands), out var k)) return k;
            k = new Kit { root = new GameObject($"people kit ({(skis ? "ski" : "board")}, {head}, {hands})").transform };
            k.root.SetParent(parent, false);
            var look = new RiderLook(head, hands, model: model);
            k.rig = new RiderRig(k.root, slots, false, skis ? Discipline.Ski : Discipline.Board, look, farOnly: true);
            k.boardRest = k.rig.board.localPosition;
            foreach (var r in k.root.GetComponentsInChildren<Renderer>()) r.enabled = false; // posed and read, never drawn
            return kits[(skis, head, hands)] = k;
        }

        /// <summary>
        /// the kits a bake poses: the one that wears `worn`, a wardrobe row; or for null, everything anybody wears
        /// (<see cref="TakePieces"/>): one kit whole, and the other head and hand pieces off a second
        /// </summary>
        IEnumerable<Kit> Kits(bool skis, int? worn)
        {
            Kit Kept(HeadPiece head, HandPiece hands, Keep keep)
            {
                var k = Get(skis, head, hands);
                k.keep = keep;
                return k;
            }
            row = worn ?? 0;
            if (worn != null)
            {
                var outfit = Wardrobe.Worn(row);
                yield return Kept(outfit.HeadPiece, outfit.HandPiece, Keep.Person);
                yield break;
            }
            yield return Kept(HeadPiece.Helmet, HandPiece.Gloves, Keep.Pieces);
            yield return Kept(HeadPiece.Beanie, HandPiece.Mitts, Keep.Spares);
        }

        /// <summary>FK from a pose table, as TS models.ts applyPose (the feet left square to the shins)</summary>
        static void ApplyPose(RiderRig rig, Pose p, float headYaw = 0)
        {
            rig[B.Hips].localPosition = V(0, p.hipsY, 0);
            rig[B.Hips].localRotation = Euler(-p.hipsRot.x, p.hipsRot.y, p.hipsRot.z, true);
            rig[B.Spine].localRotation = Euler(-p.torso.x * 0.4f, p.torso.y * 0.4f, p.torso.z * 0.4f);
            rig[B.Spine1].localRotation = Euler(-p.torso.x * 0.3f, p.torso.y * 0.3f, p.torso.z * 0.3f);
            rig[B.Spine2].localRotation = Euler(-p.torso.x * 0.3f, p.torso.y * 0.3f, p.torso.z * 0.3f);
            rig[B.Neck].localRotation = Euler(-p.head.x * 0.4f, (p.head.y + headYaw) * 0.4f, p.head.z * 0.4f);
            rig[B.Head].localRotation = Euler(-p.head.x * 0.6f, (p.head.y + headYaw) * 0.6f, p.head.z * 0.6f);
            rig[B.LeftArm].rotation = rig[B.Spine2].rotation * Euler(p.lShoulder);
            rig[B.RightArm].rotation = rig[B.Spine2].rotation * Euler(p.rShoulder);
            rig.CarryShoulders();
            rig[B.LeftForeArm].localRotation = Euler(p.lElbow * D2R, 0, 0);
            rig[B.RightForeArm].localRotation = Euler(p.rElbow * D2R, 0, 0);
            rig[B.LeftUpLeg].localRotation = Euler(p.lHip);
            rig[B.RightUpLeg].localRotation = Euler(p.rHip);
            rig[B.LeftLeg].localRotation = Euler(-p.lKnee * D2R, 0, 0);
            rig[B.RightLeg].localRotation = Euler(-p.rKnee * D2R, 0, 0);
            rig[B.LeftFoot].localRotation = Quaternion.identity;
            rig[B.RightFoot].localRotation = Quaternion.identity;
        }

        /// <summary>
        /// A skier standing across the fall line, posed into the bake through `frame` (Unity, person space). `downhill` is
        /// +1 when the slope falls to the skier's right, -1 to the left; the skis roll with the snow, the legs reach them.
        /// `headYaw` turns the head a little (rad, + to the left).
        /// </summary>
        public void Skier(Matrix4x4 frame, int? worn, float slope, float downhill, float headYaw)
        {
            foreach (var k in Kits(true, worn)) Stand(k, frame, slope, downhill, headYaw);
        }

        void Stand(Kit k, Matrix4x4 frame, float slope, float downhill, float headYaw)
        {
            var rig = k.rig;
            rig.board.localRotation = Euler(0, 0, -downhill * slope);
            ApplyPose(rig, CHAT, headYaw);
            // the hips sit a little uphill of the boots, as they do standing on a slope
            var hp = rig[B.Hips].localPosition;
            rig[B.Hips].localPosition = new Vector3(-downhill * 0.04f * Mathf.Min(1, slope / 0.4f), hp.y, hp.z);
            RiderIK.PinFeet(rig, V(0, 0, -1), V(0, 0, -1));
            // hands at the hips, a little out and ahead; the poles planted beside the boots
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                rig.ReachArm(i, k.root.TransformPoint(V(s * 0.3f, 1.05f, -0.28f)),
                    k.root.TransformDirection(V(s * 0.7f, -0.4f, 0.6f).normalized));
                var grip = i == 0 ? rig.poleL : rig.poleR;
                var plant = k.root.TransformPoint(V(s * 0.42f, -s * downhill * 0.42f * Mathf.Tan(slope) + 0.02f, -0.12f));
                grip.rotation = Quaternion.FromToRotation(Vector3.down, (plant - grip.position).normalized);
            }
            Bake(k, frame);
        }

        /// <summary>RiderView's KNEE_BOW: a snowboarder's knees bowed toward each other along the board</summary>
        const float KneeBow = 0.25f;

        /// <summary>
        /// A rider on the move in one of the player's own poses (<see cref="Poses"/>), the feet on the bindings with the
        /// player's knee aim (RiderView), nose toward Unity +z, posed into the bake through `frame`. A skier's poles trail.
        /// Returns how far the worse shin leans toward the toes in its boot (deg).
        /// </summary>
        public float Riding(Matrix4x4 frame, int? worn, bool skis, Pose pose, ParkBody body = default)
        {
            float lean = 0;
            foreach (var k in Kits(skis, worn)) lean = Ride(k, frame, skis, pose, body);
            return lean;
        }

        float Ride(Kit k, Matrix4x4 frame, bool skis, Pose pose, ParkBody body)
        {
            var rig = k.rig;
            rig.board.localPosition = k.boardRest;
            rig.board.localRotation = Quaternion.identity;
            ApplyPose(rig, pose);
            var fwd = rig[B.Hips].rotation * Vector3.forward;
            var nose = rig.board.rotation * Vector3.forward;
            float bow = skis ? 0 : KneeBow;
            Vector3 lPole = fwd - nose * bow, rPole = fwd + nose * bow;
            float sit = SitOverBoots(rig, lPole, rPole);
            RiderIK.PinFeet(rig, lPole, rPole, RiderView.Boot);
            // in the air nothing has to stay over the feet, and folded forward no shoulder gets behind the front leg for a melon
            float behind = !skis && body.Grabs(out double held) == ParkPose.Melon ? (float)held : 0;
            FoldOver(rig, sit * (1 - behind));
            GrabMiss = ReachForGrab(rig, skis, body);
            if (skis)
            {
                var trail = k.root.TransformDirection(new Vector3(0, -1, -0.5f).normalized);
                rig.poleL.rotation = Quaternion.FromToRotation(Vector3.down, trail);
                rig.poleR.rotation = Quaternion.FromToRotation(Vector3.down, trail);
            }
            Bake(k, frame);
            return Mathf.Max(Lean(rig.ankleL, rig[B.LeftLeg]), Lean(rig.ankleR, rig[B.RightLeg]));

            static float Lean(Transform boot, Transform knee)
            {
                var shin = Quaternion.Inverse(boot.rotation) * (knee.position - boot.position);
                return Mathf.Atan2(shin.z, shin.y) * Mathf.Rad2Deg;
            }
        }

        /// <summary>how far the last <see cref="Riding"/> body's hand stops short of its grab (m); 0 with none</summary>
        public float GrabMiss { get; private set; }

        /// <summary>
        /// A grab's hand to the edge it holds, as far on its way as `body` is into the grab: a grab that stops short of the board reads
        /// as a wave. Returns how far short it stops (m)
        /// </summary>
        static float ReachForGrab(RiderRig rig, bool skis, ParkBody body)
        {
            // the board's half width, a ski's, and the soles under the ankles (m)
            const float edge = 0.13f, ski = 0.06f, sole = 0.09f;
            var grab = body.Grabs(out double share);
            if (share <= 0) return 0;
            Vector3 up = rig.board.up, toe = Toes(rig), nose = rig.board.forward, right = rig.board.right;
            Vector3 left = rig.ankleL.position - up * sole, other = rig.ankleR.position - up * sole, middle = (left + other) / 2;
            int side = grab == ParkPose.Indy ? 1 : 0;
            float along = grab == ParkPose.Melon ? 0.2f : side == 1 ? -0.06f : 0.06f;
            Vector3 hold = skis
                ? grab == ParkPose.Indy ? other + right * ski - nose * 0.05f : grab == ParkPose.Melon ? left - right * ski - nose * 0.05f
                    : other - right * ski + nose * 0.2f
                : middle + (grab == ParkPose.Melon ? -toe : toe) * edge + nose * along;
            var hand = rig[side == 0 ? B.LeftHand : B.RightHand];
            BendTo(rig, side, hold, (float)share);
            Vector3 target = Vector3.Lerp(hand.position, hold, (float)share);
            var outward = skis ? right * (side == 0 ? -1 : 1) - nose * 0.5f : nose * (side == 0 ? 1 : -1) - toe * 0.5f;
            rig.ReachArm(side, target, outward.normalized);
            return Vector3.Distance(hand.position, target);
        }

        /// <summary>the most the back bends for a grab, over what the pose has (deg), and how much of that the head keeps out of</summary>
        const float BendMost = 95, HeadUp = 0.8f;

        /// <summary>
        /// the back bent, `share` of the way, until this side's straight arm gets to `hold`; the other arm stays up, for balance
        /// </summary>
        static void BendTo(RiderRig rig, int side, Vector3 hold, float share)
        {
            Transform spine = rig[B.Spine], head = rig[B.Head], arm = rig[side == 0 ? B.LeftArm : B.RightArm];
            Transform free = rig[side == 0 ? B.RightArm : B.LeftArm], fore = rig[side == 0 ? B.LeftForeArm : B.RightForeArm];
            var hand = rig[side == 0 ? B.LeftHand : B.RightHand];
            // a little left in the elbow
            float length = 0.96f * (Vector3.Distance(arm.position, fore.position) + Vector3.Distance(fore.position, hand.position));
            Vector3 up = arm.position - spine.position, to = hold - spine.position;
            // the angle at the spine of a triangle with the shoulder's and the hold's distances and the arm's length for sides
            float cos = (up.sqrMagnitude + to.sqrMagnitude - length * length) / (2 * up.magnitude * to.magnitude);
            float bend = Vector3.Angle(up, to) - Mathf.Acos(Mathf.Clamp(cos, -1, 1)) * Mathf.Rad2Deg;
            if (bend <= 0) return;
            var axis = Vector3.Cross(up, to);
            Quaternion looks = head.rotation, held = free.rotation;
            bend = Mathf.Min(bend, BendMost) * share;
            spine.rotation = Quaternion.AngleAxis(bend, axis) * spine.rotation;
            head.rotation = Quaternion.Slerp(head.rotation, looks, HeadUp);
            free.rotation = held;
        }

        /// <summary>the most the hips go back (as RiderView's) and up for the shins to stand in their boots (m)</summary>
        const float SitBack = 0.26f, RiseMost = 0.4f;
        const int Tries = 10;
        /// <summary>how far the neck comes forward for each metre the hips went back, to keep the weight over the feet; the most the
        /// back leans (deg), and the pelvis's part of a fold</summary>
        const float NeckForward = 1.6f, BackMost = 68, PelvisShare = 0.55f;

        /// <summary>the way the toes point, level with the board</summary>
        static Vector3 Toes(RiderRig rig) =>
            Vector3.ProjectOnPlane(rig.ankleL.forward + rig.ankleR.forward, rig.board.up).normalized;

        /// <summary>
        /// RiderView's low stance, still and on flat snow: the hips go back, and up only where that is not enough, until both
        /// shins can stand in their boots; held over the feet a deep pose kneels. Before the feet are pinned. Returns how far back (m)
        /// </summary>
        static float SitOverBoots(RiderRig rig, Vector3 lPole, Vector3 rPole)
        {
            Vector3 up = rig.board.up, back = -Toes(rig);
            bool Fits(B leg, Transform boot, Vector3 pole, Vector3 by) => RiderIK.OverBoot(rig, rig[leg].position + by, boot.position,
                boot.rotation, pole, RiderView.Boot).lean <= RiderView.Boot.forward;
            bool Stands(Vector3 by) => Fits(B.LeftUpLeg, rig.ankleL, lPole, by) && Fits(B.RightUpLeg, rig.ankleR, rPole, by);
            float Least(float most, System.Func<float, Vector3> move)
            {
                if (Stands(move(0))) return 0;
                float low = 0;
                for (int i = 0; i < Tries; i++)
                {
                    float mid = (low + most) / 2;
                    if (Stands(move(mid))) most = mid; else low = mid;
                }
                return most;
            }
            float rise = Least(RiseMost, m => up * m + back * SitBack);
            float sit = Least(SitBack, m => up * rise + back * m);
            rig[B.Hips].position += up * rise + back * sit;
            return sit;
        }

        /// <summary>
        /// The back folded forward about the hip joints by as much as the hips `sit` back; the legs and head keep their turn, and
        /// the hands their height, or a fold for a jump would drag one on the snow
        /// </summary>
        static void FoldOver(RiderRig rig, float sit)
        {
            Vector3 toe = Toes(rig), up = rig.board.up;
            Transform hips = rig[B.Hips], left = rig[B.LeftUpLeg], right = rig[B.RightUpLeg];
            var pivot = (left.position + right.position) / 2;
            var spine = rig[B.Neck].position - pivot;
            float x = Vector3.Dot(spine, toe), y = Vector3.Dot(spine, up), reach = Mathf.Sqrt(x * x + y * y);
            float leans = Mathf.Atan2(x, y) * Mathf.Rad2Deg;
            float to = Mathf.Asin(Mathf.Clamp((x + NeckForward * sit) / reach, -1, 1)) * Mathf.Rad2Deg;
            float fold = Mathf.Min(to, BackMost) - leans;
            if (fold <= 0) return;
            var keep = new[] { left, right, rig[B.LeftArm], rig[B.RightArm], rig[B.Head] };
            var was = System.Array.ConvertAll(keep, t => t.rotation);
            float lHand = Vector3.Dot(rig[B.LeftHand].position, up), rHand = Vector3.Dot(rig[B.RightHand].position, up);
            Quaternion Turn(float deg) => Quaternion.AngleAxis(deg, Vector3.Cross(up, toe));
            var pelvis = Turn(fold * PelvisShare);
            hips.position = pivot + pelvis * (hips.position - pivot);
            hips.rotation = pelvis * hips.rotation;
            rig[B.Spine].rotation = Turn(fold * (1 - PelvisShare)) * rig[B.Spine].rotation;
            for (int i = 0; i < keep.Length; i++) keep[i].rotation = was[i];
            rig.CarryShoulders();
            Raise(rig[B.LeftArm], rig[B.LeftHand], lHand);
            Raise(rig[B.RightArm], rig[B.RightHand], rHand);
            rig.CarryShoulders();

            void Raise(Transform arm, Transform hand, float height)
            {
                var reaches = hand.position - arm.position;
                float dropped = Mathf.Max(0, height - Vector3.Dot(hand.position, up));
                arm.rotation = Quaternion.FromToRotation(reaches, reaches + up * dropped) * arm.rotation;
            }
        }

        /// <summary>
        /// A rider seated on a chair or a cabin's bench in the player's own seated pose (Poses.BoardSeated, SkiSeated), as
        /// RiderView seats the player: the legs by FK with the feet square to the shins, the gear hung from the feet, a
        /// skier's poles hanging a little ahead. In a cabin the gear rides in the rack outside, so none is baked. Facing
        /// Unity +z with the backside SEAT_TOP over the origin, posed into the bake through `frame`.
        /// </summary>
        public void Seated(Matrix4x4 frame, int? worn, bool skis, bool cabin)
        {
            foreach (var k in Kits(skis, worn)) Seat(k, frame, skis, cabin);
        }

        void Seat(Kit k, Matrix4x4 frame, bool skis, bool cabin)
        {
            var rig = k.rig;
            rig.board.localPosition = k.boardRest;
            rig.board.localRotation = Quaternion.identity;
            var pose = skis ? Poses.SkiSeated : Poses.BoardSeated;
            ApplyPose(rig, pose);
            rig[B.LeftFoot].localRotation = Euler(-pose.lHip.x + pose.lKnee * D2R, 0, 0);
            rig[B.RightFoot].localRotation = Euler(-pose.rHip.x + pose.rKnee * D2R, 0, 0);
            rig.HangCarriersFromFeet();
            var gear = skis ? new[] { rig.board, rig.poleL, rig.poleR } : new[] { rig.board };
            if (skis)
            {
                var hang = k.root.TransformDirection(new Vector3(0, -1, 0.3f).normalized);
                rig.poleL.rotation = Quaternion.FromToRotation(Vector3.down, hang);
                rig.poleR.rotation = Quaternion.FromToRotation(Vector3.down, hang);
            }
            foreach (var g in gear) g.gameObject.SetActive(!cabin);
            Bake(k, frame);
            foreach (var g in gear) g.gameObject.SetActive(true);
            rig.RestCarriers();
        }

        /// <summary>A snowboarder sitting on the snow facing downhill (+x), posed into the bake through `frame`</summary>
        public void Sitter(Matrix4x4 frame, int? worn, float slope)
        {
            foreach (var k in Kits(false, worn)) Sit(k, frame, slope);
        }

        void Sit(Kit k, Matrix4x4 frame, float slope)
        {
            var rig = k.rig;
            // the board lies flat on the snow below the seat, toe edge downhill, across the fall line
            const float Out = 0.62f;
            rig.board.localPosition = V(Out, -Out * Mathf.Tan(slope) + 0.01f, 0);
            rig.board.localRotation = Euler(0, 0, -slope);
            ApplyPose(rig, SIT);
            // knees up and a little out over the board
            RiderIK.PinFeet(rig, V(0.5f, 1, 0), V(0.5f, 1, 0));
            // forearms resting on the knees, hands hanging just past them
            for (int i = 0; i < 2; i++)
            {
                var kp = k.root.InverseTransformPoint(rig[i == 0 ? B.LeftLeg : B.RightLeg].position);
                float side = Mathf.Sign(-kp.z); // three.js z
                rig.ReachArm(i, k.root.TransformPoint(new Vector3(kp.x + 0.12f, kp.y - 0.02f, kp.z * 0.6f)),
                    k.root.TransformDirection(V(0, -0.6f, side).normalized));
            }
            Bake(k, frame);
        }

        /// <summary>the posed body and its gear</summary>
        void Bake(Kit k, Matrix4x4 frame)
        {
            k.rig.FinishPose();
            Add(k, frame);
        }

        /// <summary>every live mesh of the kit it keeps, each vertex skinned (or carried) into root space, then through `frame`</summary>
        void Add(Kit k, Matrix4x4 frame)
        {
            var root = k.root;
            var toFrame = frame * root.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                Mesh mesh;
                Matrix4x4[] bonesM = null;
                bool[] sleeve = null;
                if (r is SkinnedMeshRenderer sk)
                {
                    mesh = sk.sharedMesh;
                    var bp = mesh.bindposes;
                    bonesM = new Matrix4x4[bp.Length];
                    for (int i = 0; i < bp.Length; i++) bonesM[i] = toFrame * sk.bones[i].localToWorldMatrix * bp[i];
                    sleeve = System.Array.ConvertAll(sk.bones, b => b.IsChildOf(k.rig[B.LeftArm]) || b.IsChildOf(k.rig[B.RightArm]));
                    mesh.GetBoneWeights(weights);
                }
                else mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var m = toFrame * r.transform.localToWorldMatrix;
                mesh.GetVertices(scratch);
                var mats = r.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    // a rig mesh keeps a submesh per material slot below its last used one, empty where unused (the body's
                    // Board slot): no colour of its own, or a cabin rider would bake an empty board submesh
                    if (mesh.GetSubMesh(sub).indexCount == 0) continue;
                    int slot = System.Array.IndexOf(slots, mats[Mathf.Min(sub, mats.Length - 1)]);
                    // poles, bindings and a ski's sides wear the helmet's and boots' slots: here they are gear, in one dark colour
                    bool gear = r.name.StartsWith("pole") || r.name.StartsWith("binding") || r.name.StartsWith("ski") && slot == (int)M.Boots;
                    if (gear) slot = (int)PersonPart.Gear;
                    bool head = slot == (int)M.Helmet, spare = head || slot == (int)M.Gloves;
                    if (k.keep == Keep.Spares && !spare) continue;
                    var piece = k.keep == Keep.Person || !spare ? PersonPiece.Body
                        : k.keep == Keep.Spares ? (head ? PersonPiece.Beanie : PersonPiece.Mitts)
                        : head ? PersonPiece.Helmet : PersonPiece.Gloves;
                    var into = bake[(int)piece];
                    mesh.GetTriangles(tris, sub);
                    var made = new Dictionary<(int, int, bool), int>();
                    bool jacket = slot == (int)M.Jacket && sleeve != null;
                    for (int i = 0; i < tris.Count; i += 3)
                    {
                        int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                        bool aOn = OnArm(a) >= SleeveFrom, bOn = OnArm(b) >= SleeveFrom, cOn = OnArm(c) >= SleeveFrom;
                        if (aOn == bOn && bOn == cOn)
                        {
                            into.t.Add(Vertex(a, a, aOn)); into.t.Add(Vertex(b, b, aOn)); into.t.Add(Vertex(c, c, aOn));
                            continue;
                        }
                        // the seam runs through it: round to where `a` is the corner on its own, then cut both edges from it
                        if (aOn == bOn) (a, b, c, aOn) = (c, a, b, cOn);
                        else if (aOn == cOn) (a, b, c, aOn) = (b, c, a, bOn);
                        into.t.Add(Vertex(a, a, aOn)); into.t.Add(Vertex(a, b, aOn)); into.t.Add(Vertex(a, c, aOn));
                        into.t.Add(Vertex(a, b, !aOn)); into.t.Add(Vertex(b, b, !aOn)); into.t.Add(Vertex(c, c, !aOn));
                        into.t.Add(Vertex(a, b, !aOn)); into.t.Add(Vertex(c, c, !aOn)); into.t.Add(Vertex(a, c, !aOn));
                    }

                    // how much of a vertex the arm carries (0 to 1)
                    float OnArm(int vi)
                    {
                        if (!jacket) return 0;
                        var w = weights[vi];
                        return (sleeve[w.boneIndex0] ? w.weight0 : 0) + (sleeve[w.boneIndex1] ? w.weight1 : 0)
                            + (sleeve[w.boneIndex2] ? w.weight2 : 0) + (sleeve[w.boneIndex3] ? w.weight3 : 0);
                    }

                    // the vertex where the seam crosses the edge from `p` to `q`, one for each side; p is q: that one
                    int Vertex(int p, int q, bool onArm)
                    {
                        if (p > q) (p, q) = (q, p);
                        if (made.TryGetValue((p, q, onArm), out int ni)) return ni;
                        made[(p, q, onArm)] = ni = into.v.Count;
                        if (made.TryGetValue((p, q, !onArm), out int twin)) seams.Add((twin, ni));
                        into.uv.Add(Texel(onArm ? PersonPart.Sleeves : (PersonPart)slot, row));
                        into.v.Add(p == q ? Placed(p)
                            : Vector3.Lerp(Placed(p), Placed(q), Mathf.InverseLerp(OnArm(p), OnArm(q), SleeveFrom)));
                        return ni;
                    }

                    Vector3 Placed(int vi)
                    {
                        var v = scratch[vi];
                        if (bonesM == null) return m.MultiplyPoint3x4(v);
                        var w = weights[vi];
                        return bonesM[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0 + bonesM[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1
                            + bonesM[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2 + bonesM[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                    }
                }
            }
        }

        /// <summary>the people baked so far as one mesh, one draw in <see cref="Material"/>; clears it for the next ones</summary>
        public Mesh Take(string name) => TakePieces(name, out _);

        /// <summary>the bake so far as one mesh and the piece each submesh is; clears it for the next one</summary>
        public Mesh TakePieces(string name, out PersonPiece[] pieces)
        {
            var mesh = new Mesh { name = name };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var from = new List<int>();
            var worn = new List<PersonPiece>();
            for (int i = 0; i < Pieces; i++)
            {
                if (bake[i].t.Count == 0) continue;
                worn.Add((PersonPiece)i);
                from.Add(v.Count);
                v.AddRange(bake[i].v);
                uv.AddRange(bake[i].uv);
            }
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = worn.Count;
            for (int sub = 0; sub < worn.Count; sub++) mesh.SetTriangles(bake[(int)worn[sub]].t, sub, true, from[sub]);
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            // the body is the first piece, so its seams' numbers are the mesh's
            foreach (var (a, b) in seams) normals[a] = normals[b] = (normals[a] + normals[b]).normalized;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            foreach (var (bv, buv, bt) in bake) { bv.Clear(); buv.Clear(); bt.Clear(); }
            seams.Clear();
            pieces = worn.ToArray();
            return mesh;
        }

        /// <summary>the kits, their meshes, the palette and the material (the baked people's meshes belong to StaticPeople)</summary>
        public void Destroy()
        {
            DestroyKits();
            RiderRig.Gone(Material);
            RiderRig.Gone(palette);
            foreach (var m in slots) RiderRig.Gone(m);
        }

        void DestroyKits()
        {
            foreach (var k in kits.Values)
            {
                k.rig.Destroy();
                RiderRig.Gone(k.root.gameObject);
            }
            kits.Clear();
        }
    }
}
