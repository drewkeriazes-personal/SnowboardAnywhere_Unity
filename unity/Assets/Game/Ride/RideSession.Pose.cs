using System;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Ride
{
    public sealed partial class RideSession
    {
        /// <summary>the interpolated pose after the last Tick or Place, in Unity terms</summary>
        public RidePose Pose { get; private set; }

        partial void UpdatePose()
        {
            Rider.ApplyRenderPose();
            try
            {
                var up = WorldFrame.Dir(Rider.Normal);
                var fwd = Quaternion.Euler(0, WorldFrame.Yaw(Rider.Heading), 0) * Vector3.forward;
                Pose = new RidePose
                {
                    Position = WorldFrame.ToUnity(Rider.X, Rider.Y, Rider.Z),
                    Rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, up), up),
                    Board = Quaternion.Euler(0, WorldFrame.Yaw(Rider.BoardYaw - Rider.Heading), (float)(-Rider.Edge * 180 / Math.PI)),
                };
            }
            finally { Rider.RestoreSimPose(); }
        }
    }

    /// <summary>the rider as drawn: turned to its heading on the ground normal, and the board's local turn and edge roll</summary>
    public struct RidePose
    {
        public Vector3 Position;
        public Quaternion Rotation, Board;
    }
}
