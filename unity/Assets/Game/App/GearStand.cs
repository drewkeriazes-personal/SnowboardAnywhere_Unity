using System.Collections.Generic;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The board he rides, stood on its tail on a turntable under the gear room's lamp, and the light the lamp throws on it. It
    /// turns slowly by itself and by your hand, and a board just picked comes round fast and settles. With Reduce motion it
    /// stands with its face to you until you turn it.
    /// </summary>
    sealed class GearStand
    {
        /// <summary>rad/s on its own and as a new board comes round, s to settle to it, and s it waits after your hand</summary>
        const float Cruise = 2 * Mathf.PI / 9, Arriving = 9, Settle = 0.9f, HandWait = 1.2f;
        /// <summary>m: the turntable's radius and its top, and how deep the tail sits in the block on it</summary>
        const float Radius = 0.31f, Top = 0.15f, BlockTall = 0.07f, Sunk = 0.03f;
        /// <summary>the lamp's and the fill's light on a white wall 1 m away, with the camera here and with it away</summary>
        const float LampFull = 3.8f, LampLow = 1.6f, FillFull = 2.1f;

        readonly GameObject _table, _board;
        readonly Material _beam;
        readonly Mesh[] _meshes;
        readonly Light _lamp, _fill;
        readonly Follow _speed = new Follow(), _near = new Follow();
        float _yaw, _wait;
        BoardArt? _on;

        /// <summary>the camera is at it: the lamp comes up</summary>
        public bool Near { get; set; }

        /// <param name="wood">the room's own built material</param>
        public GearStand(Transform root, Material wood, Light lamp, Light fill)
        {
            (_lamp, _fill) = (lamp, fill);
            Coat dark = Coat.Of(Surface.Timber, "#4a3323", true), top = Coat.Of(Surface.Timber, "#a87b4c", true),
                iron = Coat.Of(Surface.Enamel, "#2a2a2e", true);
            BuiltMesh foot = new BuiltMesh(), table = new BuiltMesh();
            var up = Vector3.up.ToFloat3();
            foot.Turned(default, up, new[] { (Radius + 0.03, 0.0), (Radius + 0.03, 0.05), (Radius + 0.015, 0.065), (0.0, 0.065) }, 48,
                dark);
            foot.Turned(default, up, new[] { (Radius - 0.05, 0.065), (Radius - 0.05, 0.085) }, 48, iron);
            table.Turned(default, up, new[] { (0.0, 0.085), (Radius - 0.006, 0.085), (Radius, 0.091), (Radius, Top - 0.008),
                (Radius - 0.008, (double)Top) }, 48, top.Times(0.8));
            // the top is planks, cut round together, so that it shows its turning
            const int planks = 5;
            const float round = Radius - 0.01f;
            for (int i = 0; i < planks; i++)
            {
                float from = -round + 2 * round * i / planks + 0.002f, to = from + 2 * round / planks - 0.004f;
                var outline = new List<(double, double)>();
                foreach (int s in new[] { 1, -1 })
                    for (int k = 0; k <= 8; k++)
                    {
                        float z = Mathf.Lerp(s > 0 ? from : to, s > 0 ? to : from, k / 8f);
                        outline.Add((s * Mathf.Sqrt(Mathf.Max(1e-4f, round * round - z * z)), z));
                    }
                table.Extrude(new Vector3(0, Top - 0.02f, 0).ToFloat3(), new Vector3(0, 0.024f, 0).ToFloat3(), Vector3.right.ToFloat3(),
                    Vector3.forward.ToFloat3(), outline, top.Times(0.75 + 0.12 * (i * 3 % 4)));
            }
            // the block its tail stands in: two cheeks and the gap between them
            foreach (int s in new[] { -1, 1 })
                table.Box(new Vector3(s * 0.05f, Top + BlockTall / 2, 0).ToFloat3(), new Vector3(0.045f, 0, 0).ToFloat3(), new Vector3(0,
                    BlockTall, 0).ToFloat3(),
                    new Vector3(0, 0, 0.3f).ToFloat3(), dark, 0.006);
            _meshes = new[] { BuiltLook.ToMesh(foot, "stand foot"), BuiltLook.ToMesh(table, "stand table"), Cone() };

            var at = new GameObject("board stand").transform;
            at.SetParent(root, false);
            at.localPosition = GearRoomShell.Stand;
            Part(at, _meshes[0], wood);
            _table = Part(at, _meshes[1], wood);
            _board = Part(_table.transform, null, null);
            _beam = new Material(Resources.Load<Shader>("LampBeam")) { name = "lamp beam" };
            var beam = Part(root, _meshes[2], _beam);
            beam.transform.localPosition = GearRoomShell.Lantern - Vector3.up * 0.03f;
            beam.transform.localRotation = Quaternion.LookRotation(LampTo - GearRoomShell.Lantern);
            beam.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// where its light starts, over the lamp: from the bulb itself the board's tip, half a metre off, was sixteen times as bright
        /// as its tail
        /// </summary>
        public static Vector3 LampFrom => GearRoomShell.Lantern + new Vector3(-0.24f, LampOver, 0);
        /// <summary>m, and no shadow from what is nearer the light than that: the beam the lamp hangs on, and its shade</summary>
        public const float LampOver = 1, ShadowFrom = 1.12f;

        /// <summary>what the lamp points at</summary>
        public static Vector3 LampTo => GearRoomShell.Stand + new Vector3(-0.06f, 0.35f, 0);

        static GameObject Part(Transform parent, Mesh mesh, Material mat)
        {
            var o = new GameObject(mesh != null ? mesh.name : "stand board", typeof(MeshFilter), typeof(MeshRenderer));
            o.transform.SetParent(parent, false);
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            o.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return o;
        }

        /// <summary>the lit air under the lamp, along z from it</summary>
        static Mesh Cone()
        {
            const int sides = 40;
            const float from = 0.15f, to = 0.72f, length = 2;
            Vector3[] pos = new Vector3[2 * sides + 2], nrm = new Vector3[pos.Length];
            var uv = new Vector2[pos.Length];
            var tri = new int[6 * sides];
            for (int i = 0; i <= sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                (pos[2 * i], pos[2 * i + 1]) = (d * from, d * to + Vector3.forward * length);
                nrm[2 * i] = nrm[2 * i + 1] = (d - Vector3.forward * ((to - from) / length)).normalized;
                uv[2 * i + 1] = Vector2.up;
                if (i == sides) break;
                int k = 2 * i, t = 6 * i;
                (tri[t], tri[t + 1], tri[t + 2], tri[t + 3], tri[t + 4], tri[t + 5]) = (k, k + 2, k + 1, k + 1, k + 2, k + 3);
            }
            return new Mesh { name = "lamp beam", vertices = pos, normals = nrm, uv = uv, triangles = tri };
        }

        /// <summary>the board picked, or none on skis</summary>
        public void Wear(BoardArt art, bool skis, GearWall wall, bool still)
        {
            _board.SetActive(!skis);
            if (art == _on) return;
            bool first = _on == null;
            _on = art;
            var (mesh, mat) = wall.Of(art);
            _board.name = "stand " + mesh.name;
            _board.GetComponent<MeshFilter>().sharedMesh = mesh;
            _board.GetComponent<MeshRenderer>().sharedMaterial = mat;
            // on its tail, its art toward you at no turn, its middle over the table's
            var box = mesh.bounds;
            _board.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.left);
            _board.transform.localPosition = new Vector3(0.006f, Top + BlockTall - Sunk - box.min.z, 0);
            _yaw = 0;
            _wait = 0;
            _speed.Snap(still || first ? 0 : Arriving);
        }

        /// <summary>turned by hand (rad)</summary>
        public void Turn(float by)
        {
            _yaw += by;
            _speed.Snap(0);
            _wait = HandWait;
        }

        /// <summary>where a click meets the board on the stand, or null</summary>
        public float? Before(Ray ray) => _board.activeSelf && _board.GetComponent<Renderer>().bounds.IntersectRay(ray, out float d) ? d :
            (float?)null;

        public void Frame(float dt, bool still)
        {
            _wait = Mathf.Max(0, _wait - dt);
            _speed.Spring(still || _wait > 0 ? 0 : Cruise, Settle, dt);
            _yaw = Mathf.Repeat(_yaw + _speed.x * dt, 2 * Mathf.PI);
            _table.transform.localRotation = Quaternion.Euler(0, _yaw * Mathf.Rad2Deg, 0);
            bool lit = Near && _board.activeSelf;
            if (still) _near.Snap(lit ? 1 : 0); else _near.Spring(lit ? 1 : 0, 0.4f, dt);
            _lamp.intensity = Mathf.Lerp(LampLow, LampFull, _near.x);
            _fill.intensity = FillFull * _near.x;
            _beam.SetColor("_Color", new Color(1, 0.78f, 0.52f, 0.13f * _near.x));
        }

        public void Destroy()
        {
            foreach (var m in _meshes) Object.Destroy(m);
            Object.Destroy(_beam);
        }
    }
}
