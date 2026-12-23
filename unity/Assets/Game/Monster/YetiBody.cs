using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// One yeti's bones and meshes. The bones are the game's: at rest they have no turn, and he stands with his arms hanging.
    /// The model was made with its arms lifted and its own bone axes, so each game bone carries a child that holds the model's
    /// bone where it was, and the meshes are skinned to those children; no mesh is copied. Each distance is three meshes: all
    /// of him but the face, and a head with its mouth shut or open, of which one is drawn.
    /// </summary>
    sealed class YetiBody
    {
        /// <summary>how far from hanging the arms are lifted in the model (tools/yeti_model/yeti_rig.py ARMS_OUT, deg)</summary>
        const float ArmsOut = 75;
        static readonly string[] ArmBones = { "Shoulder", "Arm", "Fore", "Hand", "Fingers", "Tips", "Thumb" };
        /// <summary>a nearer distance is taken back this share closer than it was left, so he never flickers between two</summary>
        const float Gap = 0.12f;
        /// <summary>where each distance but the last ends (m): his locks are a few pixels wide there (taste call)</summary>
        static readonly float[] Ends = { 14, 45 };
        /// <summary>all he reaches from his hips in any pose, arms up or jaw stretched, with his hair (m)</summary>
        static readonly Bounds Reach = new Bounds(new Vector3(0, 0.6f, 0.3f), new Vector3(6, 7, 6));

        /// <summary>a distance's meshes: the body, then the head shut and open</summary>
        readonly SkinnedMeshRenderer[,] meshes = new SkinnedMeshRenderer[YetiModel.Distances, 3];
        readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>(), bound = new Dictionary<string, Transform>();
        readonly Dictionary<string, Quaternion> lift = new Dictionary<string, Quaternion>();
        int distance = -1;
        bool open;

        public Transform this[string bone] => bones[bone];
        /// <summary>0 near, 1 chase, 2 far</summary>
        public int Distance => distance;

        public YetiBody(Transform body, YetiModel yeti, IReadOnlyDictionary<string, Material> materials)
        {
            var model = yeti.Model;
            var parts = model.GetComponentsInChildren<Transform>(true);
            Transform Named(string name) => Array.Find(parts, t => t.name == name);
            var hips = Named("Hips");
            if (hips == null) throw new InvalidDataException($"{model.name}: no Hips bone");
            Grow(hips, body, Vector3.zero);
            for (int d = 0; d < YetiModel.Distances; d++)
                for (int part = 0; part < 3; part++)
                {
                    string name = $"Yeti_LOD{d}" + (part == 0 ? "" : part == 1 ? "_Closed" : "_Open");
                    var source = Named(name) is { } t ? t.GetComponent<SkinnedMeshRenderer>() : null;
                    if (source == null) throw new InvalidDataException($"{model.name}: no skinned mesh {name}");
                    meshes[d, part] = Skin(source, body, materials);
                }
            Show(0, false);
        }

        static bool OnArm(string bone) => Array.Exists(ArmBones, b => bone.Length == b.Length + 1 && bone.EndsWith(b));

        /// <summary>the model's bone and all under it as the game's; `from` is its parent's joint in the model</summary>
        void Grow(Transform source, Transform parent, Vector3 from)
        {
            var bone = new GameObject(source.name).transform;
            bone.SetParent(parent, false);
            var held = lift.TryGetValue(parent.name, out var q) ? q : Quaternion.identity;
            bone.localPosition = Quaternion.Inverse(held) * (source.position - from);
            bones[source.name] = bone;
            lift[source.name] = Quaternion.Euler(0, 0, !OnArm(source.name) ? 0 : source.name[0] == 'L' ? -ArmsOut : ArmsOut);
            foreach (Transform child in source) Grow(child, bone, source.position);
        }

        SkinnedMeshRenderer Skin(SkinnedMeshRenderer source, Transform body, IReadOnlyDictionary<string, Material> materials)
        {
            var mesh = source.sharedMesh;
            foreach (var (stream, name) in new[]
            {
                (VertexAttribute.Color, "colours"), (VertexAttribute.TexCoord0, "UV0"), (VertexAttribute.TexCoord1, "UV1"),
                (VertexAttribute.TexCoord2, "UV2"), (VertexAttribute.Tangent, "tangents"),
            })
                if (!mesh.HasVertexAttribute(stream)) throw new InvalidDataException($"{source.name}: the mesh has no {name}");
            var skin = new GameObject(source.name).AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(body, false);
            skin.sharedMesh = mesh;
            var binds = mesh.bindposes;
            var placed = source.transform.localToWorldMatrix;
            skin.bones = source.bones.Select((b, i) => Bound(b, placed * binds[i].inverse)).ToArray();
            skin.rootBone = bones["Hips"];
            skin.localBounds = Reach; // fixed: bounds from his bones would miss his hair and cost a pass a frame
            skin.updateWhenOffscreen = false;
            skin.quality = SkinQuality.Bone4;
            skin.sharedMaterials = source.sharedMaterials.Select(m =>
                materials.TryGetValue(m.name, out var made) ? made
                    : throw new InvalidDataException($"{source.name}: no material for its slot {m.name}")).ToArray();
            return skin;
        }

        /// <summary>the child of a game bone that keeps the model's bone where the mesh was bound to it (`at`, in the model)</summary>
        Transform Bound(Transform source, Matrix4x4 at)
        {
            string name = source.name;
            if (bound.TryGetValue(name, out var known)) return known;
            if (!bones.TryGetValue(name, out var bone))
                throw new InvalidDataException($"the model's bone {name} is not under its Hips");
            var local = Matrix4x4.TRS(source.position, lift[name], Vector3.one).inverse * at;
            var held = new GameObject(name + " bound").transform;
            held.SetParent(bone, false);
            held.localPosition = local.GetColumn(3);
            held.localRotation = local.rotation;
            held.localScale = local.lossyScale;
            return bound[name] = held;
        }

        /// <summary>
        /// the shoulders' helpers take half of each arm's swing and none of its twist, so the chest neither tears nor wrings;
        /// after the arms are posed
        /// </summary>
        public void Settle()
        {
            Follow("LShoulder", "LArm");
            Follow("RShoulder", "RArm");
        }

        void Follow(string helper, string arm)
        {
            var half = Vector3.down + bones[arm].localRotation * Vector3.down;
            bones[helper].localRotation = half.sqrMagnitude > 1e-6f
                ? Quaternion.FromToRotation(Vector3.down, half)
                : Quaternion.Euler(0, 0, 90);
        }

        /// <summary>the distance for a viewer `metres` away, held through the gap at each border</summary>
        public static int DistanceAt(float metres, int now)
        {
            int d = 0;
            while (d < Ends.Length && metres > Ends[d] * (now > d ? 1 - Gap : 1)) d++;
            return d;
        }

        public void ShowAt(float metres, bool gaping) => Show(DistanceAt(metres, distance), gaping);

        void Show(int at, bool gaping)
        {
            if (at == distance && gaping == open) return;
            (distance, open) = (at, gaping);
            for (int d = 0; d < YetiModel.Distances; d++)
                for (int part = 0; part < 3; part++) meshes[d, part].enabled = d == at && (part == 0 || (part == 2) == gaping);
        }

        /// <summary>every mesh on, for the one drawing that readies the GPU for all of them</summary>
        public void ShowAll()
        {
            foreach (var m in meshes) m.enabled = true;
            distance = -1;
        }

        /// <summary>this yeti's own shader values, on the meshes drawn now</summary>
        public void Set(MaterialPropertyBlock block)
        {
            foreach (var m in meshes)
                if (m.enabled) m.SetPropertyBlock(block);
        }
    }
}
