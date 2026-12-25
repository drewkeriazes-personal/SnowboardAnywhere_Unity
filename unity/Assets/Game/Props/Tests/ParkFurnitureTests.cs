using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>the jumps' signs as built and painted (their places are ParkSignPlanTests'). Paints textures, so with graphics.</summary>
    public sealed class ParkFurnitureTests
    {
        [Test]
        public void AChangeOfUnitsRepaintsTheSignsWhereTheyStand()
        {
            var jumps = new[] { JumpShape.Build(JumpSize.Small, 0, 0, 0, 15), JumpShape.Build(JumpSize.Medium, 0, 60, 0, 15) };
            var park = new ParkFurniture(new Features(), new[] { jumps }, Array.Empty<JibShape>(), Array.Empty<PipeShape>(),
                Array.Empty<PipeSnow>(), (x, y) => -0.27 * y, metric: false);
            try
            {
                var signs = park.Root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "park signs");
                var material = signs.GetComponent<MeshRenderer>().sharedMaterial;
                Texture mph = material.GetTexture("_BaseMap");
                var mesh = signs.sharedMesh;
                var timber = park.Root.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "park timber");
                Assert.AreSame(BuiltLook.Material, timber.sharedMaterial, "the legs are timber");
                park.Metric = false;
                Assert.AreSame(mph, material.GetTexture("_BaseMap"), "no change, no paint");
                park.Metric = true;
                Texture kmh = material.GetTexture("_BaseMap");
                Assert.IsTrue(kmh != null && kmh != mph, "painted again");
                Assert.AreSame(kmh, material.GetTexture("_EmissionMap"), "its own light too");
                Assert.IsTrue(mph == null, "the old picture is freed");
                Assert.AreSame(mesh, signs.sharedMesh, "the boards stay");
                Assert.AreSame(material, signs.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.AreSame(BuiltLook.Material, timber.sharedMaterial);
            }
            finally { UnityEngine.Object.DestroyImmediate(park.Root); }
        }
    }
}
