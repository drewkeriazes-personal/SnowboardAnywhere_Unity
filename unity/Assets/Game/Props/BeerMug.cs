using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A glass mug of beer as three turned meshes, drawn by Resources/Beer.shader and BeerGlass.shader: the beer, its head, and
    /// the glass round them with a thick foot, ten cut panels and a swept handle. Its middle is at the origin, its rim up +y and
    /// its handle's bar on -x. Sized to the yeti's fist; the local's is the same one smaller.
    /// </summary>
    static class BeerMug
    {
        /// <summary>out to the glass, and to the middle of the handle's bar</summary>
        public const float Radius = 0.140f, Grip = 0.245f;
        /// <summary>up to the rim, and down to the foot</summary>
        public const float Rim = 0.15f, Foot = -0.20f;
        const float Inside = 0.124f, Bottom = -0.145f, Full = 0.105f;
        const int Panels = 10;

        static Vector3 Ring(float turn, float y, float r) =>
            new Vector3(Mathf.Cos(turn * 2 * Mathf.PI) * r, y, Mathf.Sin(turn * 2 * Mathf.PI) * r);

        /// <summary>an outline turned round the middle: `at` gives (radius, height) from the foot up</summary>
        static void Turned(SolidMesh mesh, int across, (float r, float y)[] at)
        {
            mesh.Patch(across, (at.Length - 1) * 3, (u, v) =>
            {
                float k = Mathf.Clamp01(v) * (at.Length - 1);
                int i = Mathf.Min((int)k, at.Length - 2);
                return Ring(u, Mathf.Lerp(at[i].y, at[i + 1].y, k - i), Mathf.Lerp(at[i].r, at[i + 1].r, k - i));
            }, Vector2.zero);
        }

        public static SolidMesh Beer()
        {
            var m = new SolidMesh();
            Turned(m, 48, new[] { (0.0f, Bottom), (0.096f, Bottom), (0.113f, Bottom + 0.008f), (Inside, Bottom + 0.026f), (Inside, Full) });
            return m;
        }

        /// <summary>from under the rim up the inside, standing over it in lumps, with one run down the outside</summary>
        public static SolidMesh Head()
        {
            var m = new SolidMesh();
            Turned(m, 48, new[] { (Inside, Full - 0.004f), (Inside, Rim) });
            m.Patch(72, 22, (u, v) =>
            {
                float turn = u * 2 * Mathf.PI, lump = 0.5f * Mathf.Sin(turn * 5) + 0.3f * Mathf.Sin(turn * 3 + 1)
                    + 0.2f * Mathf.Sin(turn * 11 + 2);
                float run = 0.006f + 0.010f * Mathf.Max(0, lump) + 0.105f * Mathf.Exp(-34 * (1 - Mathf.Cos(turn - 4.3f)));
                const float side = 0.35f;
                float over = Mathf.Max(0, v - side) / (1 - side) * Mathf.PI / 2, out_ = Mathf.Min(1, v * 8);
                float r = (Radius - 0.001f + (0.009f + 0.005f * lump) * out_) * Mathf.Cos(over);
                float y = v < side ? Mathf.Lerp(Rim - run, Rim + 0.020f, v / side) : Rim + 0.020f + 0.044f * Mathf.Sin(over);
                float cloud = 0.005f * Mathf.Sin(r * 70 + turn * 2) * Mathf.Cos(turn * 3 - r * 30) * Mathf.Sin(over * 2);
                return Ring(u, y + 0.005f * lump * Mathf.Sin(over * 2) + cloud, r);
            }, Vector2.zero);
            return m;
        }

        public static SolidMesh Glass()
        {
            var m = new SolidMesh();
            // the foot: a heavy disc, waisted where the panels start
            Turned(m, 60, new[] { (0.0f, Foot), (0.118f, Foot), (0.136f, Foot + 0.004f), (0.141f, Foot + 0.014f), (0.140f, Foot + 0.032f),
                (0.133f, Foot + 0.044f) });
            m.Patch(Panels * 12, 40, (u, v) =>
            {
                float y = Mathf.Lerp(Foot + 0.044f, Rim - 0.012f, v), p = Mathf.Repeat(u * Panels, 1) * 2 - 1;
                // each panel a shallow scoop under a round arch, plain glass above it for the lip
                float arch = Mathf.Lerp(0.105f, 0.070f, p * p), foot = Foot + 0.052f;
                float scoop = Mathf.SmoothStep(0, 1, (arch - y) / 0.012f) * Mathf.SmoothStep(0, 1, (y - foot) / 0.012f)
                    * Mathf.SmoothStep(0, 1, (1 - Mathf.Abs(p)) / 0.22f);
                return Ring(u, y, Mathf.Lerp(0.133f, Radius, Mathf.Clamp01(v * 12)) - 0.0075f * scoop);
            }, Vector2.zero);
            Turned(m, 60, new[] { (Radius, Rim - 0.012f), (0.1415f, Rim - 0.004f), (0.138f, Rim + 0.001f), (0.131f, Rim),
                (Inside, Rim - 0.006f) });
            // the handle, a rounded D of thick glass: up the bar, so its ring turns as the body's does
            const float root = 0.130f, half = 0.138f, mid = -0.012f, thick = 0.0155f;
            Vector3 Line(float t)
            {
                float a = Mathf.PI * (t - 0.5f), c = Mathf.Max(0, Mathf.Cos(a)), s = Mathf.Sin(a);
                return new Vector3(-root - (Grip - root) * Mathf.Pow(c, 0.5f), mid + half * Mathf.Sign(s)
                    * Mathf.Pow(Mathf.Abs(s), 0.62f), 0);
            }
            m.Patch(14, 48, (u, v) =>
            {
                v = Mathf.Lerp(0.004f, 0.996f, v);
                Vector3 way = (Line(v + 0.003f) - Line(v - 0.003f)).normalized, side = new Vector3(way.y, -way.x, 0);
                float a = u * 2 * Mathf.PI;
                return Line(v) + side * (thick * 0.85f * Mathf.Cos(a)) + Vector3.forward * (thick * 1.15f * Mathf.Sin(a));
            }, Vector2.zero);
            return m;
        }
    }
}
