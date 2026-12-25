using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>the park's rails and boxes in the scene (their shapes are JibKitTests')</summary>
    public sealed class ParkJibsTests
    {
        [Test]
        public void EveryJibIsOneObjectInTheSharedMaterialWithItsFarVersions()
        {
            var shapes = new[] { RailTop.Round, RailTop.FlatBar, RailTop.Double, RailTop.Tube }
                .Select((top, i) => JibShape.Build(JibType.Rail, JibProfile.Down, 11, 5 * i, 3, 0, 14, 100, 0, top))
                .Append(JibShape.Build(JibType.Box, JibProfile.Rainbow, 7.3, 30, 3, 0, 14, 100)).ToArray();
            var jibs = new ParkJibs(shapes);
            try
            {
                Assert.AreEqual(shapes.Length, jibs.root.transform.childCount);
                for (int i = 0; i < shapes.Length; i++)
                {
                    var one = jibs.root.transform.GetChild(i);
                    var at = JibKit.Origin(shapes[i]);
                    Assert.AreEqual(WorldFrame.ToUnity(at.x, at.y, at.z), one.localPosition);
                    var drawn = one.GetComponentsInChildren<MeshRenderer>();
                    Assert.AreEqual(BuiltDetail.Levels, drawn.Length);
                    Assert.IsTrue(drawn.All(r => r.sharedMaterial == BuiltLook.Material));
                    Assert.AreEqual(BuiltDetail.Levels, one.GetComponent<LODGroup>().GetLODs().Length);
                }
            }
            finally { Object.DestroyImmediate(jibs.root); }
        }
    }
}
