using System;
using System.Collections.Generic;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>The skis under the rider: a modelled rider's from <see cref="SkiShape"/>, the Original rider's TS's plank.</summary>
    public sealed partial class RiderRig
    {
        /// <summary>stations along a modelled ski, near and for the crowd</summary>
        const int SkiRows = 40, FarSkiRows = 12;

        /// <summary>the modelled skis' and bindings' meshes by name, one of each for every rider: what differs is his materials</summary>
        static readonly Dictionary<string, Mesh> SkiMeshes = new Dictionary<string, Mesh>();

        static Mesh SkiMesh(string name, Func<Mesh> make)
        {
            if (SkiMeshes.TryGetValue(name, out var mesh) && mesh != null) return mesh; // leaving play mode can take it
            mesh = make();
            mesh.name = name;
            return SkiMeshes[name] = mesh;
        }

        /// <summary>one ski `x` m out, its binding, and the ankle anchor on it, toe forward</summary>
        Transform Ski(float x, string side, bool farOnly)
        {
            var ski = New($"ski {side}", board);
            ski.localPosition = V(x, 0, 0);
            var binding = New($"binding {side}", ski);
            binding.localPosition = V(0, 0, 0.05f);
            if (model != null)
            {
                var shape = SkiShape.AllMountain;
                string far = farOnly ? " far" : "";
                Rigid($"ski base {side}", ski, SkiMesh($"ski {side}{far}", () => shape.Ski(farOnly ? FarSkiRows : SkiRows, x > 0)),
                    mats[(int)M.Board], mats[(int)M.Boots], mats[(int)M.Jacket]);
                var mesh = SkiMesh($"ski binding{far}", () => shape.Binding(farOnly));
                if (farOnly) Rigid("binding", binding, mesh, mats[(int)M.Boots]);
                else Rigid("binding", binding, mesh, mats[(int)M.Boots], mats[(int)M.Jacket]);
            }
            else
            {
                var plank = new RigMesh();
                plank.Add(0, RigMesh.Prism(SkiOutline(), 0, 0.015f));
                Rigid($"ski base {side}", ski, plank.Build("ski"), mats[(int)M.Board]);
                var block = new RigMesh();
                block.Add(0, Moved(RigMesh.Box(0.09f, 0.05f, 0.32f), 0, 0.03f, 0)); // top at 0.055
                Rigid("binding", binding, block.Build("ski binding"), mats[(int)M.Boots]);
            }
            var a = New($"ankle anchor {side}", ski);
            a.localPosition = V(0, SkiShape.Sole + ANKLE_H, 0.11f);
            return a;
        }

        /// <summary>
        /// TS's ski shape (x, y): from (-sw, -sl + 0.1) a quadratic curve round (-sw, -sl) to (0, -sl), another round
        /// (sw, -sl) to (sw, -sl + 0.1), then straight to (sw, sl) and (-sw, sl); three.js's 12 segments a curve. The
        /// shape's y is three.js z, so the round end is the tip.
        /// </summary>
        static List<Vector2> SkiOutline()
        {
            const float sl = 0.85f, sw = 0.05f;
            const int seg = 12;
            var o = new List<Vector2>();
            void Quad(Vector2 a, Vector2 c, Vector2 b)
            {
                for (int i = 0; i < seg; i++)
                {
                    float t = (float)i / seg, u = 1 - t;
                    o.Add(u * u * a + 2 * u * t * c + t * t * b);
                }
            }
            Quad(new Vector2(-sw, -sl + 0.1f), new Vector2(-sw, -sl), new Vector2(0, -sl));
            Quad(new Vector2(0, -sl), new Vector2(sw, -sl), new Vector2(sw, -sl + 0.1f));
            o.Add(new Vector2(sw, -sl + 0.1f));
            o.Add(new Vector2(sw, sl));
            o.Add(new Vector2(-sw, sl));
            return o;
        }
    }
}
