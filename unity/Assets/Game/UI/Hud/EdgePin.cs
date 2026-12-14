using UnityEngine;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Where a HUD mark for a point in the world goes: over the point while it is on screen, else pinned to the screen's
    /// edge in its direction (behind the camera, mirrored), as TS TrialHud places the finish arrow.
    /// </summary>
    public static class EdgePin
    {
        /// <summary>the point is on screen: in front of the camera and inside 92 % of the width and 90 % of the height</summary>
        public static bool OnScreen(Vector3 viewport, out Vector2 ndc)
        {
            ndc = new Vector2(viewport.x * 2 - 1, viewport.y * 2 - 1);
            return viewport.z >= 0 && Mathf.Abs(ndc.x) < 0.92f && Mathf.Abs(ndc.y) < 0.9f;
        }

        /// <summary>the edge spot (panel px, y down) and the turn (rad, clockwise from up) toward a point off screen</summary>
        public static Vector2 Pin(Vector3 viewport, Vector2 size, out float angle)
        {
            bool behind = viewport.z < 0;
            float nx = viewport.x * 2 - 1, ny = viewport.y * 2 - 1;
            float ax = behind ? -nx : nx, ay = behind ? -ny : ny, m = Mathf.Max(Mathf.Abs(ax), Mathf.Abs(ay));
            if (m == 0) m = 1;
            ax /= m; ay /= m;
            angle = Mathf.Atan2(ax, ay);
            return new Vector2((ax * 0.88f + 1) / 2 * size.x, (1 - ay * 0.85f) / 2 * size.y);
        }
    }
}
