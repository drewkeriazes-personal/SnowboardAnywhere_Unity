using UnityEngine;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>Where a world point shows through the camera's lens, for what the HUD lays over the picture.</summary>
    public static class LensView
    {
        /// <summary>
        /// <see cref="Camera.WorldToViewportPoint(Vector3)"/>, moved to where the curved lens shows it; the same point with no
        /// curve, and for one behind the camera, which only says which side to point to
        /// </summary>
        public static Vector3 Viewport(Camera cam, Vector3 world) => Viewport(cam, world, out _);

        /// <param name="zoom">how much larger the lens shows a thing there than the camera drew it</param>
        public static Vector3 Viewport(Camera cam, Vector3 world, out float zoom)
        {
            var v = cam.WorldToViewportPoint(world);
            zoom = 1;
            if (v.z <= 0 || !cam.TryGetComponent<GoggleLens>(out var lens)) return v;
            var bend = lens.Bend;
            double x = v.x * 2 - 1, y = v.y * 2 - 1;
            zoom = (float)bend.Zoom(x, y);
            var (sx, sy) = bend.ToSeen(x, y);
            return new Vector3((float)(sx + 1) / 2, (float)(sy + 1) / 2, v.z);
        }
    }
}
