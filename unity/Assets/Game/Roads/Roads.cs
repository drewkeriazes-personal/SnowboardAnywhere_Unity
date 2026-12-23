using System.Linq;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using UnityEngine;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>
    /// FEAT-443 (U-54): TS Roads.ts in Unity. The road network as two draped meshes (major and minor kinds, so two draw
    /// calls), built by <see cref="RoadNetwork"/> and kept on the drawn terrain by <see cref="Drape"/>; normals are the
    /// pack's ground normal, as TS. The minor network hides when the focus is 2 km outside the pack's bounds.
    /// `onSnow` is the "Roads and trails on snow" setting (BUG-042, default off).
    /// </summary>
    public sealed class Roads : MonoBehaviour
    {
        public const string ShaderName = "SnowboardAnywhere/Roads";

        TerrainLod terrain;
        [Tooltip("Roads.shader (a reference keeps it in a player build); empty: found by name")]
        public Shader shader;
        [Tooltip("The transform whose position hides the minor roads; empty: the main camera")]
        public Transform focus;
        /// <summary>the bridge decks, whose plane is the normal of a road on a bridge (TS reads the pack's, which has them)</summary>
        public BridgeDecks decks;

        public bool OnSnow { get; private set; }
        Material material;
        Drape major, minor;
        GameObject majorGo, minorGo;
        PackReader pack;

        public void Init(TerrainLod terrain, bool onSnow = false)
        {
            this.terrain = terrain;
            pack = terrain.Pack;
            material = new Material(shader != null ? shader : Shader.Find(ShaderName)) { name = "Roads" };
            majorGo = Part("roads major");
            minorGo = Part("roads minor");
            SetOnSnow(onSnow, true);
        }

        GameObject Part(string name)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>the settings toggle (BUG-042): rebuilds both meshes</summary>
        public void SetOnSnow(bool v, bool force = false)
        {
            if (v == OnSnow && !force) return;
            OnSnow = v;
            var net = new RoadNetwork(pack.Features);
            major?.Dispose();
            minor?.Dispose();
            major = Make(net, majorGo, false);
            minor = Make(net, minorGo, true);
        }

        Drape Make(RoadNetwork net, GameObject go, bool minorKinds)
        {
            var r = net.Build(pack.Features.Roads.Where(f => RoadNetwork.IsMinor(f.Kind) == minorKinds), OnSnow);
            var d = new Drape(terrain, r.x, r.y, r.z, r.color, r.index, MeshTopology.Triangles, RoadNetwork.LIFT, false, true);
            var mf = go.GetComponent<MeshFilter>();
            if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
            mf.sharedMesh = d.mesh;
            return d;
        }

        void LateUpdate()
        {
            using var mark = FrameMarks.Of("roads");
            var f = focus != null ? focus : Camera.main != null ? Camera.main.transform : null;
            if (pack != null) Tick(f != null ? f.position : Vector3.zero);
        }

        /// <summary>one frame after the terrain's Tick: follow the frame origin, re-drape what the LOD changed, hide far minor roads</summary>
        public void Tick(Vector3 focusUnity)
        {
            transform.position = Drape.Anchor;
            major.Update(Normal);
            minor.Update(Normal);
            var (x, y, _) = World.WorldFrame.ToPack(focusUnity);
            var b = pack.Meta.Bounds;
            minorGo.SetActive(x > b.MinX - 2000 && x < b.MaxX + 2000 && y > b.MinY - 2000 && y < b.MaxY + 2000);
        }

        void OnDestroy() { major?.Dispose(); minor?.Dispose(); }

        double[] Normal(double x, double y, double[] o) => decks != null ? decks.GroundNormal(pack, x, y, o) : pack.GroundNormal(x, y, o);

        static void Destroy(Object o) { if (Application.isPlaying) Object.Destroy(o); else DestroyImmediate(o); }
    }
}
