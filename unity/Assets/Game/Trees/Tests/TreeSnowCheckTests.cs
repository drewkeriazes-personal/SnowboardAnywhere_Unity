using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.Vfx;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// Where the snow lies on a near tree (TreeKit.hlsl TreeNearSnow), on the GPU: along the branches by the baked map, down
    /// the windward side of a trunk, and exactly as before with the switch off, on parts of no kind (every part past the pads'
    /// fade) and on snow ghosts. That the map keeps the amount of snow: dotnet SnowCatchTests.
    /// </summary>
    public sealed class TreeSnowCheckTests
    {
        struct Case { public float Up, Hold, Y, N, Load, Ghost, K, Kind, Map; public Vector2 Normal; }

        static Case Bough(float n, float map, float load = 0.7f) =>
            new Case { Up = 1, Hold = 1, Y = 0.3f, N = n, Load = load, K = 1, Kind = KitMesh.BranchCard, Map = map, Normal = Vector2.up };

        static Case Trunk(float degrees, float n, float load) => new Case
        {
            Up = 0, Hold = 0.2f, Y = 0.1f, N = n, Load = load, K = 1, Kind = KitMesh.NearTrunk, Map = 0.5f,
            Normal = new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad)),
        };

        [SetUp]
        public void NeedsAGpu()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a GPU (no -nographics)");
        }

        [Test]
        public void TheShaderBlendsAsTheBakeDoes()
        {
            var cases = new Case[11 * 11];
            for (int i = 0; i < cases.Length; i++) cases[i] = Bough(i % 11 / 10f, i / 11 / 10f);
            var got = Run(cases);
            for (int i = 0; i < cases.Length; i++)
                Assert.That(got[i].w, Is.EqualTo(SnowCatch.Blend(cases[i].N, cases[i].Map, SnowCatch.MapShare)).Within(1e-5),
                    $"noise {cases[i].N}, map {cases[i].Map}");
        }

        [Test]
        public void SnowLiesOnTheStemBeforeTheNeedles()
        {
            var got = Run(new[] { Bough(0.5f, 0.85f, 0.35f), Bough(0.5f, 0.15f, 0.35f) });
            Assert.That(got[0].x, Is.GreaterThan(0.9f), "on the stem");
            Assert.That(got[1].x, Is.LessThan(0.1f), "out on the needles");
        }

        [Test]
        public void NoKindIsTodaysSnow()
        {
            var cases = Mixed(kind: 0, ghost: 0);
            foreach (var g in Run(cases)) Assert.That(g.x, Is.EqualTo(g.z).Within(1e-5f));
        }

        [Test]
        public void SnowGhostsKeepTheirCrust()
        {
            foreach (float kind in new[] { KitMesh.BranchCard, KitMesh.NearTrunk })
                foreach (var g in Run(Mixed(kind, ghost: 1))) Assert.That(g.x, Is.EqualTo(g.z).Within(1e-5f), $"kind {kind}");
        }

        [Test]
        public void TheSwitchPutsTodaysSnowBack()
        {
            foreach (float kind in new[] { KitMesh.BranchCard, KitMesh.NearTrunk })
                foreach (var g in Run(Mixed(kind, ghost: 0), pads: 0))
                {
                    Assert.That(g.x, Is.EqualTo(g.z).Within(1e-5f), $"kind {kind}");
                    Assert.That(g.y, Is.InRange(0.88f, 1), "and its light");
                }
        }

        [Test]
        public void ABareOrShakenTreeHasNoSnow()
        {
            // a shaken tree's load comes in as 0 (TreeNear.shader)
            foreach (var g in Run(new[] { Bough(1, 1, 0), Trunk(153, 1, 0) })) Assert.That(g.x, Is.LessThan(0.01f));
        }

        [Test]
        public void ATrunkCarriesSnowOnItsWindwardSideAlone()
        {
            const int Turns = 72;
            foreach (float load in new[] { 0.35f, 0.7f, 1 })
            {
                var cases = new Case[Turns * 3];
                for (int i = 0; i < cases.Length; i++) cases[i] = Trunk(i / 3 * 360f / Turns, i % 3 * 0.5f, load);
                var got = Run(cases);
                float windward = 0;
                for (int i = 0; i < cases.Length; i++)
                {
                    float facing = Vector2.Dot(cases[i].Normal, -FallingSnow.CalmWind.normalized);
                    if (facing < 0.05f) Assert.That(got[i].x, Is.Zero, $"load {load}: lee side, {i / 3 * 360 / Turns} degrees");
                    if (facing > 0.95f) windward = Mathf.Max(windward, got[i].x);
                }
                Assert.That(windward, Is.GreaterThan(0.9f), $"load {load}: into the wind");
            }
        }

        struct Lit { public float H, R, Y; public Vector3 Sun, Normal; }

        static Vector4 LightOf(float y, Vector3 sun, Vector3 normal = default)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeSnowCheck.compute");
            using var b = new ComputeBuffer(1, 9 * 4);
            using var o = new ComputeBuffer(1, 16);
            b.SetData(new[] { new Lit { H = 12, R = 2, Y = y, Sun = sun.normalized, Normal = normal } });
            int k = cs.FindKernel("Light");
            cs.SetBuffer(k, "Lits", b); cs.SetBuffer(k, "LightOut", o);
            cs.Dispatch(k, 1, 1, 1);
            var got = new Vector4[1];
            o.GetData(got);
            return got[0];
        }

        /// <summary>its shade is read on the sun's ray from the trunk, clear of its own crown: a 12 m tree of 2 m radius</summary>
        [Test]
        public void ATreesShadeIsReadPastItsOwnCrown()
        {
            foreach (float y in new[] { 0f, 4, 12 })
                foreach (var sun in new[] { new Vector3(1, 0.05f, 0), new Vector3(0.7f, 0.4f, -0.6f), new Vector3(0.1f, 1, 0), Vector3.up })
                {
                    Vector3 at = LightOf(y, sun), way = at - new Vector3(0, y, 0);
                    Assert.That(float.IsNaN(at.x + at.y + at.z) || float.IsInfinity(at.sqrMagnitude), Is.False, $"{y} m up, sun {sun}");
                    Assert.That(new Vector2(at.x, at.z).magnitude > 2.5f || at.y > 12,
                        $"{y} m up, sun {sun}: clear of the crown, got {at}");
                    Assert.That(Vector3.Angle(way, sun), Is.LessThan(0.1f), "on the way to the sun");
                }
        }

        [Test]
        public void SunlitSnowLightsTheUndersideOfABoughAlone()
        {
            var sun = new Vector3(1, 0.5f, 0);
            float under = LightOf(4, sun, Vector3.down).w, side = LightOf(4, sun, Vector3.right).w;
            Assert.That(under, Is.GreaterThan(0.1f));
            Assert.That(side, Is.EqualTo(under / 2).Within(1e-5f));
            Assert.That(LightOf(4, sun, Vector3.up).w, Is.Zero, "nothing from above");
            Assert.That(LightOf(4, new Vector3(1, -0.1f, 0), Vector3.down).w, Is.Zero, "and none with the sun down");
        }

        /// <summary>the lumps' shading comes from the noise's worked slope: it is the noise the snow is cut with, and its slope</summary>
        [Test]
        public void TheLumpsSlopeIsTheNoises()
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeSnowCheck.compute");
            var r = new System.Random(3);
            var at = new Vector4[64];
            for (int i = 0; i < at.Length; i++)
                at[i] = new Vector4((float)r.NextDouble() * 9, (float)r.NextDouble() * 9, (float)r.NextDouble() * 9);
            using var bi = new ComputeBuffer(at.Length, 16);
            using var bo = new ComputeBuffer(at.Length * 2, 16);
            bi.SetData(at);
            int k = cs.FindKernel("Slope");
            cs.SetBuffer(k, "At", bi);
            cs.SetBuffer(k, "SlopeOut", bo);
            cs.Dispatch(k, 1, 1, 1);
            var got = new Vector4[at.Length * 2];
            bo.GetData(got);
            for (int i = 0; i < at.Length; i++)
                Assert.That(Vector4.Distance(got[2 * i], got[2 * i + 1]), Is.LessThan(0.03f), $"at {at[i]}: {got[2 * i]}, {got[2 * i + 1]}");
        }

        /// <summary>the edge cut fine up close lies where the wide one does, so a near tree wears as much snow as a far one</summary>
        [Test]
        public void AFineEdgeKeepsTheAmountOfSnow()
        {
            foreach (float load in new[] { 0.2f, 0.35f, 0.7f, 1 })
            {
                // the noise's own spread, from the bake's copy of it
                var r = new System.Random(7);
                var cases = new Case[4096];
                for (int i = 0; i < cases.Length; i++)
                    cases[i] = Bough((float)SnowCatch.Noise(r.NextDouble() * 97, r.NextDouble() * 97, r.NextDouble() * 97), 0.5f, load);
                float wide = 0, fine = 0;
                foreach (var g in Run(cases)) wide += g.x / cases.Length;
                foreach (var g in Run(cases, edge: 0.01f)) fine += g.x / cases.Length;
                Assert.That(fine, Is.EqualTo(wide).Within(0.03f), $"load {load}");
            }
        }

        struct CapCase { public float Start, Load; public Vector2 At; public float Hold, Dist; }

        /// <summary>a close tree's lumps of snow: gone from a bare bough, wider and deeper with the load</summary>
        [Test]
        public void ALumpOfSnowComesAndGoesWithTheLoad()
        {
            var got = RunCaps(
                new CapCase { Start = 0, Load = 0 },
                new CapCase { Start = 0.2f, Load = 0.15f },
                new CapCase { Start = 0.2f, Load = 0.35f },
                new CapCase { Start = 0.2f, Load = 1 });
            Assert.That(got[0].x, Is.LessThan(0), "a shaken bough is bare");
            Assert.That(got[1].x, Is.LessThan(0), "nor has a lump begun under the load it starts at");
            Assert.That(got[2].x, Is.InRange(0.1f, 0.55f), "a light load is a small pad");
            Assert.That(got[2].y, Is.GreaterThan(0.05f), "with a height of its own, not a flat scrap");
            Assert.That(got[3].x, Is.GreaterThan(1.3f * got[2].x), "a full one is wider");
            Assert.That(got[3].y, Is.EqualTo(0.215f).Within(0.001f), "0.1 radii of 2 m, over the needles");
        }

        /// <summary>
        /// out from a lump's middle its snow ends once and stays ended, so it has no hole; and it ends inside its mesh, whose edge is
        /// 1 or more from the middle, so none is cut off straight
        /// </summary>
        [Test]
        public void ALumpOfSnowHasNoHoleAndEndsInsideItsMesh([Values(0.35f, 0.7f, 1f)] float load)
        {
            const int steps = 20;
            var cases = new List<CapCase>();
            for (int lump = 0; lump < 12; lump++)
                for (int way = 0; way < 24; way++)
                    for (int k = 1; k <= steps; k++)
                    {
                        float a = way * Mathf.PI / 12, d = (float)k / steps;
                        cases.Add(new CapCase { Start = lump * 0.027f, Load = load, At = new Vector2(d * Mathf.Cos(a), d * Mathf.Sin(a)) });
                    }
            var got = RunCaps(cases.ToArray());
            for (int i = 0; i < got.Length; i += steps)
            {
                for (int k = 1; k < steps; k++)
                    Assert.That(got[i + k].x, Is.LessThan(got[i + k - 1].x), $"lump start {cases[i].Start}, step {k}: snow outside a gap");
                Assert.That(got[i].x, Is.GreaterThan(0), $"lump start {cases[i].Start}: a hole in the middle");
                Assert.That(got[i + steps - 1].x, Is.LessThan(0), $"lump start {cases[i].Start}: it reaches the mesh's edge");
            }
        }

        [Test]
        public void TheCloseFormEasesBeforeTheHandoverAndBoughsShelterTheTrunk()
        {
            Shader.SetGlobalVector("_TreeBandClose", new Vector4(-2, -1, 11, 21));
            var got = RunCaps(
                new CapCase { Dist = 3, Hold = 0.2f }, new CapCase { Dist = 12, Hold = 0.15f }, new CapCase { Dist = 16, Hold = 0 });
            Assert.That(got[0].w, Is.EqualTo(1).Within(1e-5f), "whole near the rider");
            Assert.That(got[1].w, Is.InRange(0.36f, 0.99f));
            Assert.That(got[2].w, Is.EqualTo(0.35f).Within(1e-4f), "sunk by the middle of the crossfade");
            Assert.That(got[0].z, Is.EqualTo(1).Within(1e-5f), "a bare trunk stands in the wind");
            Assert.That(got[2].z, Is.Zero, "one among its boughs does not");
        }

        static Vector4[] RunCaps(params CapCase[] cases)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeSnowCheck.compute");
            using var bc = new ComputeBuffer(cases.Length, 6 * 4);
            using var bo = new ComputeBuffer(cases.Length, 16);
            bc.SetData(cases);
            int k = cs.FindKernel("Cap");
            cs.SetBuffer(k, "CapCases", bc); cs.SetBuffer(k, "CapOut", bo);
            cs.Dispatch(k, (cases.Length + 63) / 64, 1, 1);
            var got = new Vector4[cases.Length];
            bo.GetData(got);
            return got;
        }

        static Case[] Mixed(float kind, float ghost)
        {
            var r = new System.Random(4);
            float F() => (float)r.NextDouble();
            var cases = new Case[256];
            for (int i = 0; i < cases.Length; i++)
                cases[i] = new Case
                {
                    Up = F() * 2 - 1, Hold = F(), Y = F(), N = F(), Load = F(), Ghost = ghost, K = 1, Kind = kind, Map = F(),
                    Normal = new Vector2(F() - 0.5f, F() - 0.5f).normalized,
                };
            return cases;
        }

        static Vector4[] Run(Case[] cases, float pads = 1, float edge = 0.12f)
        {
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Game/Trees/Tests/TreeSnowCheck.compute");
            Assert.IsNotNull(cs, "TreeSnowCheck.compute");
            using var bc = new ComputeBuffer(cases.Length, 11 * 4);
            using var bo = new ComputeBuffer(cases.Length, 16);
            bc.SetData(cases);
            int k = cs.FindKernel("Snow");
            cs.SetFloat("_TreeSnowPads", pads);
            cs.SetFloat("Edge", edge);
            cs.SetBuffer(k, "Cases", bc); cs.SetBuffer(k, "SnowOut", bo);
            cs.Dispatch(k, (cases.Length + 63) / 64, 1, 1);
            var got = new Vector4[cases.Length];
            bo.GetData(got);
            return got;
        }
    }
}
