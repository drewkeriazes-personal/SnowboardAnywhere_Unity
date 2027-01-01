using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-118 board flex (TS RiderRig.ts bendBoard and deckY): the deck strips bend along their rows and the bindings
    /// ride the bend. The loaded end stays flat up to the back foot, past it the board rises as u^3 (2 - u) (no kink at the
    /// foot, steepening to the tip), walked as a bend angle so the board keeps its length. Worked in three.js's frame
    /// (z negated from Unity's, RigMath) so the numbers are the TS ones. A modelled board with no weight on it also takes its
    /// camber back: its ends drop below the feet, which stay where they are. Allocates nothing per bend.
    /// </summary>
    public sealed class BoardFlex
    {
        /// <summary>stations along the board, the back foot's place from the loaded end (0..1), the tip's rise at full load (m)</summary>
        const float T0 = 0.3f, RISE = 0.28f;
        public const int N = 41;

        /// <summary>how far an unweighted board's middle stands off flat snow, how far in from its tips it touches, and the feet's place (m)</summary>
        const float CAMBER = 0.008f, CONTACT = 0.19f, FEET = 0.29f;

        /// <summary>half the board's length, and where its middle is along the deck, three.js z (m): the feet are not always at its middle</summary>
        readonly float half, middle;
        readonly Mesh mesh;
        readonly Vector3[] rest, restN, pos, nrm;
        readonly Transform[] bindings;
        /// <summary>each binding's rest height and z (three.js) and its rest rotation, which the bend tilts</summary>
        readonly float[] bindY, bindZ;
        readonly Quaternion[] bindQ;
        /// <summary>each station's bent z and height (three.js frame, board local), and its bend angle about x</summary>
        readonly float[] zs = new float[N], ys = new float[N], ang = new float[N];
        /// <summary>how far each vertex drops with the camber out (m)</summary>
        readonly float[] drop;
        float oz, oy, oa;

        /// <summary>the current bend: 0 flat .. 1 full load (a little under 0 on the pop), and the loaded end (-1 tail, +1 nose)</summary>
        public float amount { get; private set; }
        public int dir { get; private set; } = -1;
        /// <summary>the share of the camber showing: 0 under a rider's weight .. 1 in the air or in the hand</summary>
        public float loose { get; private set; }

        /// <summary>`mesh` is the deck (every vertex bends); the bindings are children of the deck, in their rest place</summary>
        public BoardFlex(Mesh mesh, Transform[] bindings, float half, bool cambered, float ahead = 0)
        {
            this.half = half;
            middle = -ahead;
            this.mesh = mesh;
            rest = mesh.vertices; restN = mesh.normals;
            pos = (Vector3[])rest.Clone(); nrm = (Vector3[])restN.Clone();
            drop = new float[rest.Length];
            for (int i = 0; cambered && i < rest.Length; i++) drop[i] = Arch(-rest[i].z - middle) - Arch(FEET);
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

        /// <summary>the camber's fall from the middle to `z` (m)</summary>
        float Arch(float z)
        {
            float s = Mathf.Sin(Mathf.PI / 2 * Mathf.Min(1, Mathf.Abs(z) / (half - CONTACT)));
            return CAMBER * s * s;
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

        /// <summary>FEAT-118: bend to `amt` with the load on `d` (-1 the tail: nose up, an ollie or a tail press; +1 the nose), `free` of the camber out</summary>
        public void Bend(float amt, int d, float free = 0)
        {
            if (Mathf.Abs(amt) < 1e-4f) amt = 0;
            if (amt == amount && (amt == 0 || d == dir) && free == loose) return;
            amount = amt; dir = d; loose = free;
            float s = d < 0 ? 1 : -1; // the loaded end's z sign (three.js): the tail (+z) for an ollie
            float len = 2 * half, ds = len / (N - 1);
            float x = 0, y = 0;
            for (int i = 0; i < N; i++)
            {
                float t = (float)i / (N - 1), slope = 0;
                if (t > T0) { float u = (t - T0) / (1 - T0); slope = amt * RISE * (6 * u * u - 4 * u * u * u) / (1 - T0) / len; }
                float th = Mathf.Atan(slope);
                if (i > 0) { x += ds * Mathf.Cos(th); y += ds * Mathf.Sin(th); }
                zs[i] = middle + s * (half - x); ys[i] = y; ang[i] = th * s; // + about x lifts the nose (-z)
            }
            for (int v = 0; v < rest.Length; v++)
            {
                // Unity z is three.js -z, on the way in and out
                Vector3 r = rest[v], rn = restN[v];
                r.y -= loose * drop[v];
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
            float ds = 2 * half / (N - 1);
            float f = Mathf.Clamp((half - s * (z - middle)) / ds, 0, N - 1);
            int i = Mathf.Min(N - 2, (int)f);
            float k = f - i;
            oz = zs[i] + (zs[i + 1] - zs[i]) * k; oy = ys[i] + (ys[i + 1] - ys[i]) * k; oa = ang[i] + (ang[i + 1] - ang[i]) * k;
        }
    }
}
