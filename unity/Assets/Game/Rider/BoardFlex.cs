using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-118 board flex (TS RiderRig.ts bendBoard and deckY): the deck strips bend along their rows and the bindings
    /// ride the bend. The loaded end stays flat up to the back foot, past it the board rises as u^3 (2 - u) (no kink at the
    /// foot, steepening to the tip), walked as a bend angle so the board keeps its length. Worked in three.js's frame
    /// (z negated from Unity's, RigMath) so the numbers are the TS ones. Allocates nothing per bend.
    /// </summary>
    public sealed class BoardFlex
    {
        /// <summary>half the board's length (m), stations along it, the back foot's place from the loaded end (0..1), the tip's rise at full load (m)</summary>
        const float HALF = RiderRig.BOARD_HALF, T0 = 0.3f, RISE = 0.28f;
        public const int N = 41;

        readonly Mesh mesh;
        readonly Vector3[] rest, restN, pos, nrm;
        readonly Transform[] bindings;
        /// <summary>each binding's rest height and z (three.js) and its rest rotation, which the bend tilts</summary>
        readonly float[] bindY, bindZ;
        readonly Quaternion[] bindQ;
        /// <summary>each station's bent z and height (three.js frame, board local), and its bend angle about x</summary>
        readonly float[] zs = new float[N], ys = new float[N], ang = new float[N];
        float oz, oy, oa;

        /// <summary>the current bend: 0 flat .. 1 full load (a little under 0 on the pop), and the loaded end (-1 tail, +1 nose)</summary>
        public float amount { get; private set; }
        public int dir { get; private set; } = -1;

        /// <summary>`mesh` is the deck (every vertex bends); the bindings are children of the deck, in their rest place</summary>
        public BoardFlex(Mesh mesh, Transform[] bindings)
        {
            this.mesh = mesh;
            rest = mesh.vertices; restN = mesh.normals;
            pos = (Vector3[])rest.Clone(); nrm = (Vector3[])restN.Clone();
            this.bindings = bindings;
            bindY = new float[bindings.Length]; bindZ = new float[bindings.Length]; bindQ = new Quaternion[bindings.Length];
            for (int i = 0; i < bindings.Length; i++)
            {
                var p = bindings[i].localPosition;
                bindY[i] = p.y; bindZ[i] = -p.z; bindQ[i] = bindings[i].localRotation;
            }
            // room for the bend, so the board is never culled while its tip is up
            var b = mesh.bounds;
            b.Expand(2 * (RISE + 0.05f));
            mesh.bounds = b;
            mesh.MarkDynamic();
        }

        /// <summary>BUG-047: the base's height (board local, m) at three.js z on the current bend; 0 when flat or past the tips</summary>
        public float DeckY(float z)
        {
            if (amount == 0) return 0;
            for (int i = 0; i < N - 1; i++)
            {
                float a = zs[i], b = zs[i + 1];
                if ((z - a) * (z - b) <= 0 && a != b) return ys[i] + (ys[i + 1] - ys[i]) * (z - a) / (b - a);
            }
            return 0;
        }

        /// <summary>FEAT-118: bend to `amt` with the load on `d` (-1 the tail: nose up, an ollie or a tail press; +1 the nose)</summary>
        public void Bend(float amt, int d)
        {
            if (Mathf.Abs(amt) < 1e-4f) amt = 0;
            if (amt == amount && (amt == 0 || d == dir)) return;
            amount = amt; dir = d;
            float s = d < 0 ? 1 : -1; // the loaded end's z sign (three.js): the tail (+z) for an ollie
            const float len = 2 * HALF, ds = len / (N - 1);
            float x = 0, y = 0;
            for (int i = 0; i < N; i++)
            {
                float t = (float)i / (N - 1), slope = 0;
                if (t > T0) { float u = (t - T0) / (1 - T0); slope = amt * RISE * (6 * u * u - 4 * u * u * u) / (1 - T0) / len; }
                float th = Mathf.Atan(slope);
                if (i > 0) { x += ds * Mathf.Cos(th); y += ds * Mathf.Sin(th); }
                zs[i] = s * (HALF - x); ys[i] = y; ang[i] = th * s; // + about x lifts the nose (-z)
            }
            for (int v = 0; v < rest.Length; v++)
            {
                // Unity z is three.js -z, on the way in and out
                Vector3 r = rest[v], rn = restN[v];
                At(s, -r.z);
                float c = Mathf.Cos(oa), sn = Mathf.Sin(oa), nz = -rn.z;
                pos[v] = new Vector3(r.x, oy + r.y * c, -(oz + r.y * sn));
                nrm[v] = new Vector3(rn.x, rn.y * c - nz * sn, -(rn.y * sn + nz * c));
            }
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            for (int i = 0; i < bindings.Length; i++)
            {
                At(s, bindZ[i]);
                bindings[i].localPosition = V(0, oy + bindY[i] * Mathf.Cos(oa), oz + bindY[i] * Mathf.Sin(oa));
                bindings[i].localRotation = Euler(oa, 0, 0) * bindQ[i];
            }
        }

        /// <summary>a rest z (three.js) to its bent station, linear between stations, into oz, oy, oa</summary>
        void At(float s, float z)
        {
            const float ds = 2 * HALF / (N - 1);
            float f = Mathf.Clamp((HALF - s * z) / ds, 0, N - 1);
            int i = Mathf.Min(N - 2, (int)f);
            float k = f - i;
            oz = zs[i] + (zs[i + 1] - zs[i]) * k; oy = ys[i] + (ys[i + 1] - ys[i]) * k; oa = ang[i] + (ang[i + 1] - ang[i]) * k;
        }
    }
}
