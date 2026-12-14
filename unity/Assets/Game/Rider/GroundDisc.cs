using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// A square grid draped on the snow round a point, its round soft edge drawn by GhostGlow from the uv: the Fire
    /// ghost's light on the snow and Shadow's pool of darkness.
    /// </summary>
    sealed class GroundDisc
    {
        readonly IGround _ground;
        readonly Transform _root;
        readonly Mesh _mesh;
        readonly Vector3[] _verts;
        readonly int _grid;
        readonly float _radius, _lift;

        /// <summary>
        /// <paramref name="grid"/> points a side, <paramref name="radius"/> m out and <paramref name="lift"/> m over the snow
        /// </summary>
        public GroundDisc(string name, Transform parent, IGround ground, Material material, int grid, float radius, float lift)
        {
            _ground = ground;
            _grid = grid; _radius = radius; _lift = lift;
            _verts = new Vector3[grid * grid];
            _mesh = Grid(name, grid);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = _mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            _root = go.transform;
            go.SetActive(false);
        }

        public bool Shown => _root.gameObject.activeSelf;

        /// <summary>laid on the snow round pack (<paramref name="x"/>, <paramref name="y"/>)</summary>
        public void Show(double x, double y)
        {
            if (!Shown) _root.gameObject.SetActive(true);
            var parent = _root.parent;
            double centre = _ground.groundHeight(x, y);
            for (int j = 0; j < _grid; j++)
                for (int i = 0; i < _grid; i++)
                {
                    double px = x + (2.0 * i / (_grid - 1) - 1) * _radius, py = y + (2.0 * j / (_grid - 1) - 1) * _radius;
                    double h = _ground.groundHeight(px, py);
                    if (double.IsNaN(h)) h = centre;
                    _verts[j * _grid + i] = parent.InverseTransformPoint(WorldFrame.ToUnity(px, py, h + _lift));
                }
            _mesh.vertices = _verts;
            _mesh.RecalculateBounds();
        }

        public void Hide()
        {
            if (Shown) _root.gameObject.SetActive(false);
        }

        public void Destroy()
        {
            RiderRig.Gone(_mesh);
            RiderRig.Gone(_root.gameObject);
        }

        /// <summary>a grid over the unit square in uv, its vertices set by <see cref="Show"/></summary>
        static Mesh Grid(string name, int n)
        {
            var uv = new Vector2[n * n];
            var tri = new int[(n - 1) * (n - 1) * 6];
            int t = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    uv[j * n + i] = new Vector2((float)i / (n - 1), (float)j / (n - 1));
                    if (i == n - 1 || j == n - 1) continue;
                    int k = j * n + i;
                    tri[t++] = k; tri[t++] = k + n; tri[t++] = k + 1;
                    tri[t++] = k + 1; tri[t++] = k + n; tri[t++] = k + n + 1;
                }
            var colours = new Color[uv.Length];
            for (int i = 0; i < colours.Length; i++) colours[i] = Color.white;
            var m = new Mesh { name = name, vertices = new Vector3[uv.Length], uv = uv, colors = colours, triangles = tri };
            m.MarkDynamic();
            return m;
        }
    }
}
