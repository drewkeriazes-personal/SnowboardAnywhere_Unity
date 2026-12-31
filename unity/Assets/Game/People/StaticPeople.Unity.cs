using System;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>The static people's GameObjects: a baked mesh per shown spot under <see cref="group"/>.</summary>
    public sealed partial class StaticPeople
    {
        public sealed partial class Spot
        {
            /// <summary>its baked mesh while <see cref="built"/></summary>
            public MeshRenderer mesh;
        }

        public readonly Transform group;
        readonly PeopleBake bake;

        /// <summary>the plan for the pack (its start, landmarks and SLOW sign sites kept clear) in -people's mode, none settled yet</summary>
        public StaticPeople(PackReader pack, DemGround ground, ColliderFeed feed, Transform parent = null,
            PeopleMode mode = PeopleMode.Planned)
            : this(pack, ground, feed, mode)
        {
            group = new GameObject("static people").transform;
            group.SetParent(parent, false);
            bake = new PeopleBake(group);
        }

        /// <summary>the body the people baked from now on wear (Settings > Rider model)</summary>
        public RiderBody.RiderModel Model { get => bake.Model; set => bake.Model = value; }

        /// <summary>bake its mesh (both skiers of a pair, or the sitter) at its spot</summary>
        partial void Build(Spot s)
        {
            var p = s.plan;
            int Row(int k) => Wardrobe.Row(OutfitOf(p, k), WhoOf(p, k));
            Vector3 Size(int k) => Vector3.one * (float)Wardrobe.Height(WhoOf(p, k));
            if (p.kind == PersonKind.pair)
            {
                double cx = -s.fy * s.turn, cy = s.fx * s.turn;
                for (int k = 0; k < 2; k++)
                {
                    int sg = k == 0 ? -1 : 1;
                    double px = sg * (cx * PAIR_HALF + s.fx * PAIR_STAGGER), py = sg * (cy * PAIR_HALF + s.fy * PAIR_STAGGER);
                    double pz = ground.terrainHeight(s.x + px, s.y + py) - s.z;
                    // the first faces along the contour toward the second, the second back at the first
                    double hx = -sg * cx, hy = -sg * cy;
                    double rx = hy, ry = -hx; // its right
                    float downhill = rx * s.fx + ry * s.fy >= 0 ? 1 : -1;
                    // the skis just on the snow (the drawn terrain is not quite the sampled one)
                    var frame = Matrix4x4.TRS(V((float)px, (float)pz + 0.02f, (float)-py),
                        Euler(0, (float)Math.Atan2(-hx, hy), 0), Size(k));
                    bake.Skier(frame, Row(k), (float)s.slope, downhill, (k == 0 ? 1 : -1) * 0.12f * (float)(p.seed - 0.5));
                }
            }
            else bake.Sitter(Matrix4x4.TRS(V(0, -0.02f, 0), Euler(0, (float)Math.Atan2(s.fy, s.fx), 0), Size(0)), Row(0), (float)s.slope);
            var go = new GameObject(p.kind == PersonKind.pair ? $"skier pair {p.id}" : $"sitting snowboarder {p.id}");
            go.transform.SetParent(group, false);
            go.transform.position = WorldFrame.ToUnity(s.x, s.y, s.z);
            go.AddComponent<MeshFilter>().sharedMesh = bake.Take(go.name);
            s.mesh = go.AddComponent<MeshRenderer>();
            s.mesh.sharedMaterial = bake.Material;
        }

        partial void DropMesh(Spot s)
        {
            if (s.mesh == null) return;
            RiderBody.RiderRig.Gone(s.mesh.GetComponent<MeshFilter>().sharedMesh);
            RiderBody.RiderRig.Gone(s.mesh.gameObject);
            s.mesh = null;
        }

        partial void CastShadows(Spot s, bool on)
        {
            var mode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (s.mesh.shadowCastingMode != mode) s.mesh.shadowCastingMode = mode;
        }

        partial void Destroyed()
        {
            bake.Destroy();
            RiderBody.RiderRig.Gone(group.gameObject);
        }
    }
}
