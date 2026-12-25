using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// A hand's hold on something thin with an edge (a board, skis): where, and which way the hand is turned, so its edge
    /// runs between the fingers and the thumb. The two holds are the open hand's (tools/rider_model/grip.py), whose numbers these are.
    /// </summary>
    public readonly struct Grip
    {
        /// <summary>the middle of the thing at its edge, and the fingers' and the palm's directions, in its own frame</summary>
        public readonly Vector3 Edge, Fingers, Palm;
        /// <summary>the place in the hand that is on the edge: toward the back of the hand, and up the arm (m from the wrist)</summary>
        readonly Vector2 _on;

        Grip(Vector3 edge, Vector3 fingers, Vector3 palm, Vector2 on) { Edge = edge; Fingers = fingers; Palm = palm; _on = on; }

        const float HookLean = 20 * D2R;

        /// <summary>
        /// the edge in the crook of the fingers: `inward` from the edge into the thing, past the palm, and the fingertips on its
        /// face `far`
        /// </summary>
        public static Grip Hooked(Vector3 edge, Vector3 inward, Vector3 far)
        {
            float c = Mathf.Cos(HookLean), s = Mathf.Sin(HookLean);
            return new Grip(edge, far * s - inward * c, inward * s + far * c, new Vector2(-0.022f, -0.108f));
        }

        /// <summary>the edge resting on the palm, the fingers up the face `far`</summary>
        public static Grip Cupped(Vector3 edge, Vector3 inward, Vector3 far) => new Grip(edge, far, inward, new Vector2(-0.019f, -0.075f));

        public static Grip Lerp(in Grip a, in Grip b, float t) => t <= 0 ? a : new Grip(Vector3.Lerp(a.Edge, b.Edge, t),
            Vector3.Slerp(a.Fingers, b.Fingers, t), Vector3.Slerp(a.Palm, b.Palm, t), Vector2.Lerp(a._on, b._on, t));

        /// <summary>the same hold on a board whose edge is `m` further out</summary>
        public Grip Outward(float m) => new Grip(Edge + Vector3.right * (Mathf.Sign(Edge.x) * m), Fingers, Palm, _on);

        /// <summary>the wrist's place and the hand bone's turn on a thing at `frame`; `side` 0 the left hand, 1 the right</summary>
        public (Vector3 wrist, Quaternion hand) On(Matrix4x4 frame, int side)
        {
            Vector3 up = -frame.MultiplyVector(Fingers), outer = -frame.MultiplyVector(Palm);
            float s = side == 1 ? 1 : -1; // the back of the right hand is its +x
            var hand = Quaternion.LookRotation(Vector3.Cross(s * outer, up), up);
            return (frame.MultiplyPoint3x4(Edge) - hand * new Vector3(s * _on.x, _on.y, 0), hand);
        }
    }

    /// <summary>
    /// How the gear is carried on foot: its place in the chest's (Spine2) frame and how the right hand holds it, in
    /// the gear's own frame, all written in three.js axes (x right, y up, z back) through RigMath. Port of the CARRY table
    /// in game/src/world/riderView/FootPose.ts, with a hold for its point on the edge.
    /// </summary>
    public sealed class GearCarry
    {
        /// <summary>the gear in the chest's frame walking, and scrambling (flatter); `CrawlLift` m higher scrambling</summary>
        public Quaternion Rotation { get; }
        public Quaternion CrawlRotation { get; }
        public Vector3 Position { get; }
        public float CrawlLift { get; }
        /// <summary>the right hand's hold on the gear</summary>
        public Grip RightGrip { get; }
        /// <summary>skis: the balance point on the shoulder sits this far from the gear's origin (its own frame)</summary>
        public Vector3 Balance { get; }

        GearCarry(Quaternion rotation, Quaternion crawlRotation, Vector3 position, float crawlLift, Grip rightGrip, Vector3 balance)
        {
            Rotation = rotation; CrawlRotation = crawlRotation; Position = position; CrawlLift = crawlLift;
            RightGrip = rightGrip; Balance = balance;
        }

        /// <summary>
        /// The snowboard under the rider's right arm, as people walk with one: base against the hip, nose forward and a
        /// little up, the arm down over it nearly straight between the bindings and the fingers hooked under its lower
        /// (toe) edge. Scrambling it goes flatter and higher, so the tail stays off the slope.
        /// </summary>
        public static readonly GearCarry Board = new GearCarry(Basis(V(0, 0.32f, -1), V(1, 0.18f, 0)),
            Basis(V(0, 0.2f, -1), V(1, 0.18f, 0)), V(0.262f, -0.35f, -0.02f), 0.12f,
            Grip.Hooked(V(0.1248f, BoardMid, 0), V(-1, 0, 0), V(0, -1, 0)), Vector3.zero);

        /// <summary>
        /// Skis together, bases touching, edge down on the right shoulder with the tips forward and a little down; the
        /// right hand over them in front, holding them down.
        /// </summary>
        public static readonly GearCarry Ski = new GearCarry(Basis(V(0, -0.3f, -1), V(1, 0, 0)), Basis(V(0, -0.3f, -1), V(1, 0, 0)),
            V(0.2f, 0.22f, 0), 0, Grip.Hooked(V(-0.05f, 0, -0.38f), V(1, 0, 0), V(0, -1, 0)), V(0.05f, 0, 0.05f));

        /// <summary>
        /// Sprinting, the snowboard goes up on the right shoulder on its edge, nose forward and up, its middle just behind
        /// the shoulder; the right hand reaches forward and holds it up by the lower edge
        /// </summary>
        public static readonly Quaternion ShoulderRotation = Basis(V(0, 0.45f, -1), V(1, 0.3f, 0));
        public static readonly Vector3 ShoulderPosition = V(0.2f, 0.1f, 0.12f);
        /// <summary>the fingers 20 degrees forward of straight across, which is as far as the wrist comes round</summary>
        public static readonly Grip ShoulderGrip = Grip.Cupped(V(0.126f, BoardMid, -0.42f), V(-1, 0, 0), V(0, -0.94f, -0.342f));

        /// <summary>the middle of the board's thickness (m)</summary>
        const float BoardMid = 0.011f;

        /// <summary>the gear's nose (its three.js -z) along `nose`, its deck (+y, the bindings' side) toward `deckOut`</summary>
        static Quaternion Basis(Vector3 nose, Vector3 deckOut) => Quaternion.LookRotation(nose, deckOut);
    }
}
