using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>
    /// The local's body. His model's rest is the pose he is seen in, the cloth hung and the folds baked there, so everything here
    /// is a small move away from it: <see cref="Rest"/> first each frame, then turns in his own space (x his right, y up, z the way
    /// he sits), then his hands.
    /// </summary>
    public sealed class LocalView
    {
        /// <summary>how far his head and his eyes turn to look at something (deg)</summary>
        const float MostYaw = 62, MostPitch = 22, MostEye = 24;

        readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>();
        readonly List<(Transform bone, Vector3 at, Quaternion turn)> _rest = new List<(Transform, Vector3, Quaternion)>();
        readonly Dictionary<Transform, Quaternion> _stood = new Dictionary<Transform, Quaternion>();
        readonly List<Material> _mats = new List<Material>();
        readonly GameObject _model;

        public Transform Root { get; }
        public Transform this[string bone] => _bones[bone];
        public bool Visible { set => _model.SetActive(value); }

        /// <param name="model">one of <see cref="LocalModel"/>'s names</param>
        public LocalView(Transform parent, string model)
        {
            var file = LocalModel.Load(model);
            Root = new GameObject("local").transform;
            Root.SetParent(parent, false);
            _model = Object.Instantiate(file.Model, Root, false);
            _model.name = file.Model.name;
            foreach (var t in _model.GetComponentsInChildren<Transform>(true))
            {
                _bones[t.name] = t;
                _rest.Add((t, t.localPosition, t.localRotation));
                _stood[t] = Quaternion.Inverse(Root.rotation) * t.rotation;
            }
            foreach (var r in _model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = file.Make(r.sharedMaterial.name);
                _mats.Add(m);
                r.sharedMaterial = m;
                r.updateWhenOffscreen = true; // he is in every view, and his hands leave the rest's bounds
            }
            LeftGrip = Grip("Left");
            RightGrip = Grip("Right");
            _leftRest = Root.InverseTransformPoint(LeftGrip.position);
            _rightRest = Root.InverseTransformPoint(RightGrip.position);
        }

        /// <summary>what each hand holds hangs here: its origin in the middle of the fist, y up out of it past the thumb</summary>
        public Transform LeftGrip { get; }
        public Transform RightGrip { get; }

        Transform Grip(string side)
        {
            var g = new GameObject(side.ToLowerInvariant() + " grip").transform;
            Vector3 at = _bones[side + "Grip"].position, up = _bones[side + "GripUp"].position - at;
            g.SetParent(_bones[side + "Hand"], false);
            g.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(Root.forward, up), up));
            return g;
        }

        /// <summary>a grip's place as he rests, in his own space</summary>
        public Vector3 RestGrip(bool left) => left ? _leftRest : _rightRest;
        readonly Vector3 _leftRest, _rightRest;

        public Vector3 Eyes => _bones["Gaze"].position;

        /// <summary>the way his head is turned from his own ahead (deg, more to his right)</summary>
        public float HeadYaw => Yaw(Root.InverseTransformDirection(Ahead));

        /// <summary>a place on his head (world), from the middle of his eyes: x his right, y up, z out of his face</summary>
        public Vector3 Head(float x, float y, float z)
        {
            Vector3 ahead = Ahead.normalized, right = Vector3.Cross(Root.up, ahead).normalized;
            return Eyes + right * x + Vector3.Cross(ahead, right) * y + ahead * z;
        }

        public void Rest()
        {
            foreach (var (bone, at, turn) in _rest) { bone.localPosition = at; bone.localRotation = turn; }
        }

        /// <summary>a bone turned from where it is, about his own axes (deg): x dips it forward, y to his right, z to his left</summary>
        public void Turn(string bone, float x, float y, float z)
        {
            var t = _bones[bone];
            t.rotation = Root.rotation * Quaternion.Euler(x, y, z) * Quaternion.Inverse(Root.rotation) * t.rotation;
        }

        /// <summary>his head, and then his eyes, to a point (world), by `w`</summary>
        public void LookAt(Vector3 to, float w)
        {
            if (w <= 0) return;
            var ahead = Root.InverseTransformDirection(Ahead);
            var want = Root.InverseTransformDirection(to - Eyes);
            float yaw = Mathf.DeltaAngle(Yaw(ahead), Yaw(want)), pitch = Mathf.DeltaAngle(Pitch(ahead), Pitch(want));
            yaw = Mathf.Clamp(yaw, -MostYaw, MostYaw) * w;
            pitch = Mathf.Clamp(pitch, -MostPitch, MostPitch) * w;
            Turn("Spine2", 0, yaw * 0.12f, 0);
            Turn("Neck", pitch * 0.3f, yaw * 0.3f, 0);
            Turn("Head", pitch * 0.55f, yaw * 0.5f, 0);
            foreach (string eye in new[] { "LeftEye", "RightEye" })
            {
                var turn = Quaternion.FromToRotation(Ahead, to - _bones[eye].position);
                _bones[eye].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, turn, MostEye),
                    w)
                    * _bones[eye].rotation;
            }
        }

        Vector3 Ahead => _bones["GazeTo"].position - _bones["Gaze"].position;
        static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        static float Pitch(Vector3 v) => -Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg;

        /// <summary>
        /// what his face does, after his head is turned: the corners of his mouth up and out by `smile` (0..1), which narrows his
        /// eyes a little, and his brows up by `brows` (-1..1). The model is made with a slight smile already, which
        /// the room's light from over him hides, so he keeps a little more of it than he shows
        /// </summary>
        public void Face(float smile, float brows, float blink)
        {
            const float atEase = 0.3f;
            float corners = Mathf.Lerp(atEase, 1, smile);
            Vector3 ahead = Ahead.normalized, right = Vector3.Cross(Root.up, ahead).normalized, up = Vector3.Cross(ahead, right);
            foreach (var (side, out_) in new[] { ("Left", -1), ("Right", 1) })
            {
                _bones[side + "Mouth"].position += corners * (0.0036f * out_ * right + 0.0062f * up - 0.0016f * ahead);
                _bones[side + "Brow"].position += 0.0034f * brows * up;
            }
            Blink(Mathf.Max(blink, 0.2f * smile));
        }

        /// <summary>both lids down over the eyes, 0..1</summary>
        void Blink(float w)
        {
            const float shut = 38;
            foreach (string lid in new[] { "LeftLid", "RightLid" }) Turn(lid, shut * w, 0, 0);
        }

        /// <summary>
        /// A hand's grip to a place (world), the hand turned by `turn`, in his own space, from how it rests. The elbow stays on the side
        /// it is on, let down by `low`.
        /// </summary>
        public void Reach(bool left, Vector3 grip, Quaternion turn, float low = 0)
        {
            string side = left ? "Left" : "Right";
            Transform upper = _bones[side + "Arm"], lower = _bones[side + "ForeArm"], hand = _bones[side + "Hand"];
            var held = left ? LeftGrip : RightGrip;
            var facing = Root.rotation * turn * _stood[hand];
            var to = grip - facing * Vector3.Scale(held.localPosition, hand.lossyScale);
            Vector3 s = upper.position, e = lower.position;
            float a = (e - s).magnitude, b = (hand.position - e).magnitude;
            float d = Mathf.Clamp((to - s).magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * 0.999f);
            var way = (to - s).normalized;
            var outward = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(e - (s + hand.position) / 2, way).normalized - Root.up * low,
                way).normalized;
            float k = (a * a - b * b + d * d) / (2 * d);
            var elbow = s + way * k + outward * Mathf.Sqrt(Mathf.Max(0, a * a - k * k));
            upper.rotation = Quaternion.FromToRotation(e - s, elbow - s) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, s + way * d - lower.position) * lower.rotation;
            hand.rotation = facing;
        }

        /// <summary>a finger bent at its knuckle (deg, more closes it)</summary>
        public void Press(bool left, string finger, float deg)
        {
            string side = left ? "Left" : "Right";
            var knuckle = _bones[side + finger + "1"];
            var hand = _bones[side + "Hand"];
            // about the line of the knuckles, whichever way the file's bones are turned
            var across = _bones[side + "Index1"].position - _bones[side + "Pinky1"].position;
            var along = _bones[side + finger + "2"].position - knuckle.position;
            var palm = (left ? LeftGrip : RightGrip).position - hand.position;
            float sign = Vector3.Dot(Vector3.Cross(across, along), palm) > 0 ? 1 : -1;
            knuckle.rotation = Quaternion.AngleAxis(sign * deg, across) * knuckle.rotation;
        }

        public void Destroy()
        {
            foreach (var m in _mats) Object.Destroy(m);
            if (Root != null) Object.Destroy(Root.gameObject);
        }
    }
}
