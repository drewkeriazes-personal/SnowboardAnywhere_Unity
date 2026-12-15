using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How the gear is carried on foot: its place in the chest's (Spine2) frame and where the right hand holds it, in
    /// the gear's own frame, all written in three.js axes (x right, y up, z back) through RigMath. Port of the CARRY table
    /// in game/src/world/riderView/FootPose.ts.
    /// </summary>
    public sealed class GearCarry
    {
        /// <summary>the gear in the chest's frame walking, and scrambling (flatter); `CrawlLift` m higher scrambling</summary>
        public Quaternion Rotation { get; }
        public Quaternion CrawlRotation { get; }
        public Vector3 Position { get; }
        public float CrawlLift { get; }
        /// <summary>the right hand's grip on the gear (its own frame)</summary>
        public Vector3 RightGrip { get; }
        /// <summary>skis: the balance point on the shoulder sits this far from the gear's origin (its own frame)</summary>
        public Vector3 Balance { get; }

        GearCarry(Quaternion rotation, Quaternion crawlRotation, Vector3 position, float crawlLift, Vector3 rightGrip, Vector3 balance)
        {
            Rotation = rotation; CrawlRotation = crawlRotation; Position = position; CrawlLift = crawlLift;
            RightGrip = rightGrip; Balance = balance;
        }

        /// <summary>
        /// The snowboard at the rider's right side, diagonal with the nose forward and up about 45 degrees, base against
        /// the body; the tail about 20 cm off the snow. The right hand holds the upper edge by the front binding, the arm
        /// nearly straight. Scrambling it goes flatter and higher, so the tail stays off the slope.
        /// </summary>
        public static readonly GearCarry Board = new GearCarry(Basis(V(0, 1, -1), V(1, 0, 0)), Basis(V(0, 0.35f, -1), V(1, 0, 0)),
            V(0.3f, -0.55f, -0.05f), 0.3f, V(-0.135f, 0.01f, -0.28f), Vector3.zero);

        /// <summary>
        /// Skis together, bases touching, edge down on the right shoulder with the tips forward and a little down; the
        /// right hand holds them in front.
        /// </summary>
        public static readonly GearCarry Ski = new GearCarry(Basis(V(0, -0.3f, -1), V(1, 0, 0)), Basis(V(0, -0.3f, -1), V(1, 0, 0)),
            V(0.2f, 0.22f, 0), 0, V(0.04f, 0, -0.38f), V(0.05f, 0, 0.05f));

        /// <summary>
        /// Sprinting, the snowboard goes up on the right shoulder on its edge, nose forward and up, its middle just behind
        /// the shoulder; the right hand reaches forward to the lower edge
        /// </summary>
        public static readonly Quaternion ShoulderRotation = Basis(V(0, 0.45f, -1), V(1, 0.3f, 0));
        public static readonly Vector3 ShoulderPosition = V(0.2f, 0.1f, 0.12f), ShoulderGrip = V(0.135f, 0, -0.42f);

        /// <summary>the gear's nose (its three.js -z) along `nose`, its deck (+y, the bindings' side) toward `deckOut`</summary>
        static Quaternion Basis(Vector3 nose, Vector3 deckOut) => Quaternion.LookRotation(nose, deckOut);
    }
}
