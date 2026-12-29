using System;
using SnowboardAnywhere.Game.Trees.Kit;
using UnityEngine;
using static SnowboardAnywhere.Game.Trees.TreeDrawMap;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>The forest's materials, meshes and buffers: made once from the kit, a material and a mesh for every draw.</summary>
    public sealed partial class TreeRenderer
    {
        // lod0 (its shadow casters), lod1, lod2, impostor, rocks (null without their shader), shrubs, young conifers, then lod0's
        // main draws: its full cards and its one-quad cards; the close trees
        Material[] mats;
        const int RockMat = 4, ShrubMat = 5, YoungMat = 6, NearMat = 7, MidMat = 8, CloseMat = 9;
        static readonly int[] Lod0Mats = { 0, NearMat, MidMat, CloseMat };
        static readonly int[] A2cMats = { 0, NearMat, MidMat, CloseMat, 1, 2, 3, ShrubMat };
        static readonly int[] NearToFar = { CloseMat, NearMat, MidMat, 1, 2, 3 };

        void MakeGpu(TreeKitAssets assets)
        {
            Kit = new TreeKitGpu(assets);
            mats = new[]
            {
                new Material(nearShader), new Material(nearShader), new Material(farShader), new Material(farShader),
                rockShader != null ? Rocks.Material(rockShader, terrainMaterial) : null,
                new Material(nearShader), new Material(nearShader), new Material(nearShader), new Material(nearShader),
                new Material(nearShader),
            };
            for (int l = 0; l < mats.Length; l++)
                if (mats[l] != null)
                {
                    mats[l].hideFlags = HideFlags.DontSave;
                    mats[l].SetFloat("_Lod", BandOf(l));
                }
            foreach (var m in new[] { mats[0], mats[1], mats[ShrubMat], mats[YoungMat], mats[NearMat], mats[MidMat], mats[CloseMat] })
            {
                m.SetTexture("_TreeAtlas", Kit.Atlas);
                m.SetTexture("_TreeDetail", Kit.Detail);
                m.SetFloat("_ThroughK", Kit.Assets.MeanThrough > 0 ? 1 / Kit.Assets.MeanThrough : 1);
            }
            mats[1].SetFloat("_WindK", 0); mats[1].SetFloat("_SnowK", 0.6f); // FEAT-157 LOD1_SNOW: a cone's whole top stands in for some boughs
            // the shrub program, still in the wind; the young firs are LOD1 cones, with their snow share and no alpha to coverage
            foreach (var m in new[] { mats[ShrubMat], mats[YoungMat] }) { m.EnableKeyword("_SHRUB"); m.SetFloat("_WindK", 0); }
            mats[YoungMat].SetFloat("_SnowK", 0.6f); mats[YoungMat].SetFloat("_A2C", 0);
            mats[CloseMat].EnableKeyword("_CLOSE");
            mats[ShrubMat].name = "shrubs"; mats[YoungMat].name = "shrubs young conifers";
            rockMeshes = mats[RockMat] != null ? Rocks.Meshes() : null;
            meshes = new Mesh[Draws];
            Array.Copy(Kit.Lod0, 0, meshes, 0, NearKits); Array.Copy(Kit.Lod1, 0, meshes, NearKits, NearKits);
            Array.Copy(Kit.Lod0, 0, meshes, ShadowDraws, NearKits); Array.Copy(Kit.Lod1, 0, meshes, ShadowDraws + NearKits, NearKits);
            Array.Copy(Kit.Lod0Mid, 0, meshes, MidDraws, NearKits);
            for (int s = 0; s < CloseOrders; s++) Array.Copy(Kit.Close, 0, meshes, CloseDraws + s * NearKits, NearKits);
            meshes[80] = Kit.Crossed; meshes[81] = Kit.Billboard;
            for (int k = 0; k < ExtraKits; k++)
                meshes[TreeDraws + k] = meshes[TreeDraws + ExtraKits + k] = k < RockKits ? rockMeshes?[k] : Kit.Shrubs[k - RockKits];
            var bucketData = new uint[Draws * 2];
            argsInit = new uint[Draws * ArgsPerDraw];
            uint slot = 0;
            for (int d = 0; d < Draws; d++)
            {
                uint cap = (uint)DrawCap(d);
                bucketData[d * 2] = slot; bucketData[d * 2 + 1] = cap;
                slot += cap;
                if (meshes[d] == null) continue;
                int sub = SubMesh(d);
                argsInit[d * ArgsPerDraw] = meshes[d].GetIndexCount(sub);
                argsInit[d * ArgsPerDraw + 2] = meshes[d].GetIndexStart(sub);
            }
            buckets = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Draws, 8);
            buckets.SetData(bucketData);
            visible = new GraphicsBuffer(GraphicsBuffer.Target.Structured, (int)slot, 4) { name = "trees visible" };
            args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, Draws, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            props = new MaterialPropertyBlock[Draws];
            for (int d = 0; d < Draws; d++)
            {
                props[d] = new MaterialPropertyBlock();
                props[d].SetBuffer(Id("_Visible"), visible);
                props[d].SetInt(Id("_Base"), (int)bucketData[d * 2]);
            }
            Slots.Grow(1024);
            Shader.SetGlobalTexture(Id("_TreeImpAlbedo"), Kit.ImpAlbedo);
            Shader.SetGlobalTexture(Id("_TreeImpNormal"), Kit.ImpNormal);
            Shader.SetGlobalTexture(Id("_TreeImpSnow"), Kit.ImpSnow);
            var hw = new float[10];
            Array.Copy(Kit.HalfW, hw, Math.Min(10, Kit.HalfW.Length));
            Shader.SetGlobalFloatArray(Id("_TreeHalfW"), hw);
        }

        /// <summary>
        /// TreeKit.hlsl's bands 4: the shrubs' own; 5 and 6: LOD0's full cards and its one-quad cards past the mid edge; 7: the
        /// close trees
        /// </summary>
        const int ShrubBand = 4, NearBand = 5, MidBand = 6, CloseBand = 7;

        static int BandOf(int mat) => mat switch
        {
            < RockMat => mat, NearMat => NearBand, MidMat => MidBand, CloseMat => CloseBand, _ => ShrubBand,
        };

        /// <summary>the material of draw d; null when its kit has none (rocks without their shader)</summary>
        public Material DrawMaterial(int d)
        {
            int kit = ExtraKit(d);
            if (kit < 0) return d < NearKits ? mats[NearMat] : d >= CloseDraws ? mats[CloseMat] : d >= MidDraws ? mats[MidMat] : mats[DrawLod(d)];
            if (kit < RockKits) return mats[RockMat];
            return mats[ShrubKit.YoungLod1(kit - RockKits) >= 0 ? YoungMat : ShrubMat];
        }
    }
}
