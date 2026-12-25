using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// How fast the camera moves, for what smears past it. One camera at a time: another one, a cut or a teleport reads as
    /// standing still for that frame, so a jump never smears the screen; a paused frame keeps the last answer.
    /// </summary>
    public sealed class CameraMotion
    {
        /// <summary>faster than this (m/s) is a cut</summary>
        const float Fastest = 60;

        /// <summary>a still's camera stands where a moving one would be: its velocity, instead of the measured one</summary>
        public Vector3? Held;

        Camera _of;
        Vector3 _at, _velocity;
        float _time;

        public Vector3 Of(Camera cam)
        {
            if (Held != null) return Held.Value;
            var at = cam.transform.position;
            float dt = Time.time - _time;
            if (cam == _of && dt == 0) return _velocity;
            _velocity = cam == _of && dt > 0 ? Between(_at, at, dt) : Vector3.zero;
            (_of, _at, _time) = (cam, at, Time.time);
            return _velocity;
        }

        /// <summary>the velocity from one place to the next, zero past <see cref="Fastest"/></summary>
        public static Vector3 Between(Vector3 from, Vector3 to, float dt)
        {
            var v = (to - from) / dt;
            return v.sqrMagnitude <= Fastest * Fastest ? v : Vector3.zero;
        }
    }
}
