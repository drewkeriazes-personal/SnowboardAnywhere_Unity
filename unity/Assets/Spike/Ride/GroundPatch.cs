using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>
    /// The spike's visible ground: one square grid mesh of the pack's DEM heights around the rider, rebuilt when the rider
    /// gets RECENTRE m from its centre. A stand-in until U-14 puts the rider on U-11's terrain.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    public sealed class GroundPatch : MonoBehaviour
    {
        const int N = 301;
        const double STEP = 4, RECENTRE = 250;

        PackReader pack;
        Vector3[] verts;
        Mesh mesh;
        double cx = double.NaN, cy = double.NaN;

        public void Init(PackReader pack)
        {
            this.pack = pack;
            verts = new Vector3[N * N];
            var tris = new int[(N - 1) * (N - 1) * 6];
            for (int j = 0, k = 0; j < N - 1; j++)
                for (int i = 0; i < N - 1; i++)
                {
                    int a = j * N + i;
                    tris[k++] = a; tris[k++] = a + N; tris[k++] = a + 1;
                    tris[k++] = a + 1; tris[k++] = a + N; tris[k++] = a + N + 1;
                }
            mesh = new Mesh { name = "GroundPatch", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.triangles = tris;
            GetComponent<MeshFilter>().sharedMesh = mesh;
            cx = cy = double.NaN;
        }

        /// <summary>keep the patch under (x, y) pack metres</summary>
        public void Follow(double x, double y)
        {
            if (!double.IsNaN(cx) && System.Math.Abs(x - cx) < RECENTRE && System.Math.Abs(y - cy) < RECENTRE) return;
            cx = System.Math.Round(x / STEP) * STEP; cy = System.Math.Round(y / STEP) * STEP;
            double half = (N - 1) / 2 * STEP;
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    double px = cx - half + i * STEP, py = cy - half + j * STEP;
                    verts[j * N + i] = PackFrame.ToUnity(px, py, pack.DemHeight(px, py));
                }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
