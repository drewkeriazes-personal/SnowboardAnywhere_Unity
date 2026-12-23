using System;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// Room for the gauge at the bottom of the picture: the third-person views hold the rider's board over it. They look down
    /// a little more, which moves the whole picture up and hides nothing, for as long as the horizon stays clear of the
    /// top; what is still missing they get by standing further back along the slope. A view that has the room already, and
    /// free look, look behind, the pipe, a lift and the grind view, are left as they are.
    /// </summary>
    public sealed partial class ChaseCamera
    {
        /// <summary>from the board's middle to its tail, the lowest of him in the picture (m)</summary>
        const float RoomTail = 0.8f;
        /// <summary>the horizon is not pushed nearer the top than this share of the picture</summary>
        const float RoomSky = 0.15f;
        /// <summary>the most a view stands back for it (m)</summary>
        const float RoomBack = 1.5f;

        /// <summary>the share of the picture's height, from the bottom, that the board stays over; 0 for none</summary>
        public float GaugeRoom { get; set; }

        /// <summary>how much of the room a view makes now: none while it looks elsewhere</summary>
        float RoomW(bool orbiting) => GaugeRoom > 0 && !orbiting ? (1 - _glanceW) * (1 - _pipeW) * (1 - GrindW) : 0;

        /// <summary>the angle from the picture's middle to a line `share` of its height in from an edge (rad)</summary>
        static float ToLine(float share, float fov) =>
            UnityMath.Atan2((1 - 2 * share) * UnityMath.Tan(fov * 0.5f * UnityMath.Deg2Rad), 1);

        /// <summary>how far down `to` is seen from `from` (rad)</summary>
        static float Down(Float3 from, Float3 to) => UnityMath.Atan2(from.Y - to.Y, UnityMath.Max(0.01f, Flat(to - from)));

        /// <summary>the board's tail on the slope, with the board pointing the way he goes</summary>
        Float3 Tail(Float3 rider, Float3 way) =>
            rider + (Float3.Up * _fall - way) * (RoomTail / UnityMath.Sqrt(1 + _fall * _fall));

        /// <summary>the pitch down that has the tail on the room's edge, as far as the horizon lets it, never less than `now`</summary>
        float RoomPitch(Float3 lens, Float3 tail, float now, float fov) =>
            UnityMath.Max(now, UnityMath.Min(Down(lens, tail) - ToLine(GaugeRoom, fov), ToLine(RoomSky, fov)));

        /// <summary>how far back along the slope `lens` goes for what looking lower than `aim` cannot give</summary>
        Float3 StandBack(Float3 lens, Float3 rider, Float3 way, Float3 aim, float fov)
        {
            var tail = Tail(rider, way);
            float t = UnityMath.Tan(RoomPitch(lens, tail, Down(lens, aim), fov) + ToLine(GaugeRoom, fov));
            float over = lens.Y - tail.Y - Flat(lens - tail) * t;
            // the tangent is under the slope's, or past straight down, only where no way back helps
            float by = over <= 0 || t <= _fall ? 0 : UnityMath.Min(RoomBack, over / (t - _fall));
            return (Float3.Up * _fall - way) * by;
        }

        /// <summary>`aim` lowered until the tail is over the room, times the weight `w`</summary>
        Float3 LookLower(Float3 aim, Float3 rider, Float3 way, float fov, float w)
        {
            float now = Down(_pos, aim), pitch = now + (RoomPitch(_pos, Tail(rider, way), now, fov) - now) * w;
            aim.Y = pitch > now ? _pos.Y - UnityMath.Tan(pitch) * Flat(aim - _pos) : aim.Y;
            return aim;
        }
    }
}
