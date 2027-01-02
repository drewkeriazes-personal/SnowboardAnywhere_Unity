using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The gear room's people on the modelled body (tools/local_model/build_heads.py): each has a head, a helmet, goggles and a
    /// neck tube of his own in place of the rider's, near and far, on a texture set of their own; and the second tone of his
    /// clothes, which is a darker share of the colour picked, so the outfit's colours still work on them.
    /// </summary>
    public sealed partial class RiderRig
    {
        const string Head = "Head", FarHead = "Head_LOD1";
        /// <summary>the slots a person's own head takes over, in its textures</summary>
        static readonly M[] OwnSlots = { M.Skin, M.Helmet, M.Goggles };
        /// <summary>the rider's pieces he goes without</summary>
        static readonly string[] Replaced = { "Rider_Skin", "Rider_Helmet", "Rider_Goggles" };

        /// <summary>the head worn over the model's (null: its own)</summary>
        readonly RiderModels.PersonHead person;

        /// <summary>the kit materials this rig is drawn in, his head's on its own textures</summary>
        Material[] Dressed()
        {
            var kit = RiderKit.Over(mats);
            if (person != null && kit != mats)
                foreach (var slot in OwnSlots) RiderKit.Retexture(kit[(int)slot], person.colour, person.normal, person.mask, person.weaves);
            return kit;
        }

        Source OwnHead(string mesh)
        {
            var root = person.file.transform;
            var r = Array.Find(person.file.GetComponentsInChildren<SkinnedMeshRenderer>(true), m => m.name == mesh);
            return Import(root, r != null ? r : throw new InvalidDataException($"{person.file.name} has no {mesh}"));
        }

        /// <summary>the near body's parts and the far one with his head on them in place of the rider's</summary>
        void PutOnHead(List<Source> near, List<Source> far)
        {
            foreach (var s in near) Tone(s);
            near.Add(OwnHead(Head));
            if (far == null) return;
            Tone(far[0]);
            far[0].subs = far[0].subs.Where(s => !OwnSlots.Contains((M)s.slot)).ToArray();
            far.Add(OwnHead(FarHead));
        }

        // ---------------------------------------------------------------- the clothes' second tone

        /// <summary>what the shader reads in UV1: 0.5 on the second tone's edge and more inside it, by this much a metre</summary>
        const float ToneScale = 10;

        /// <summary>
        /// each vertex's distance into the second tone, in the bind pose, and how dark that tone is against the colour picked. As a
        /// distance the edge is drawn a pixel wide across the triangles it crosses
        /// </summary>
        void Tone(Source s)
        {
            s.tone = new Vector2[s.pos.Length];
            foreach (var (slot, tris) in s.subs)
                if (ToneOf(Look.Model, (M)slot) is (Func<Vector3, float> inside, float dark))
                    foreach (int i in tris) s.tone[i] = new Vector2(0.5f + ToneScale * inside(s.pos[i]), dark);
        }

        /// <summary>how far inside the second tone a point of the bind pose is (m; x right, y up, z ahead), and its darkness</summary>
        static (Func<Vector3, float> inside, float dark)? ToneOf(RiderModel who, M slot) => (who, slot) switch
        {
            // navy over the chest, the shoulders and the upper arms, and dark knees
            (RiderModel.Local, M.Jacket) => (p => p.y - (p.z > 0 ? 1.262f : 1.285f), 0.2f),
            (RiderModel.Local, M.Pants) => (p => Mathf.Min(Knee(p), p.z - 0.01f), 0.15f),
            _ => null,
        };

        /// <summary>how far inside the edge of a knee's panel, a rounded rectangle 12 by 21 cm</summary>
        static float Knee(Vector3 p)
        {
            const float round = 0.03f;
            float a = Mathf.Abs(Mathf.Abs(p.x) - 0.1f) - 0.06f + round, b = Mathf.Abs(p.y - 0.47f) - 0.105f + round;
            return round - new Vector2(Mathf.Max(a, 0), Mathf.Max(b, 0)).magnitude - Mathf.Min(Mathf.Max(a, b), 0);
        }
    }
}
