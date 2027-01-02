using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The gear room's people on the shipped rig: each has his own head, near and far, on his own texture set, on the modelled
    /// body; the second tone is only on the clothes that have one; and one is dressed in his own colours without any settings.
    /// </summary>
    public sealed class RiderPeopleTests
    {
        static readonly RiderModel[] People = RiderPeople.All.Select(p => p.Model).ToArray();
        readonly List<Object> _made = new List<Object>();
        readonly List<RiderView> _views = new List<RiderView>();

        [TearDown]
        public void TearDown()
        {
            foreach (var v in _views) v.Destroy();
            foreach (var o in _made) Object.DestroyImmediate(o);
            _views.Clear();
            _made.Clear();
        }

        RiderView View(RiderLook look, Discipline discipline = Discipline.Board)
        {
            var root = new GameObject("people check");
            _made.Add(root);
            var v = new RiderView(root.transform, RiderRig.DefaultMaterials(), look, discipline);
            _views.Add(v);
            return v;
        }

        static Mesh Far(RiderRig rig) => rig.body.GetComponent<LODGroup>().GetLODs()[1].renderers.Single(r => r.name == "body far")
            .GetComponent<SkinnedMeshRenderer>().sharedMesh;

        static int[] In(Mesh mesh, M slot) => (int)slot < mesh.subMeshCount ? mesh.GetTriangles((int)slot) : new int[0];

        static int Tris(Mesh mesh, M slot) => In(mesh, slot).Length / 3;

        [Test]
        public void HasHisOwnHeadNearAndFar([ValueSource(nameof(People))] RiderModel who, [Values] Discipline discipline)
        {
            var own = RiderModels.HeadOf(who);
            Assert.IsNotNull(own, "his file is in Resources");
            RiderRig rig = View(RiderPeople.Of(who).Look, discipline).Rig, plain = View(RiderLook.Default, discipline).Rig;
            foreach (var slot in new[] { M.Skin, M.Helmet, M.Goggles })
            {
                Assert.Greater(Tris(rig.head.sharedMesh, slot), 300, $"near {slot}");
                Assert.AreNotEqual(Tris(plain.head.sharedMesh, slot), Tris(rig.head.sharedMesh, slot), $"{slot}: not the rider's too");
                Assert.Greater(Tris(Far(rig), slot), 20, $"far {slot}");
                Assert.AreSame(own.Colour, rig.worn[(int)slot].GetTexture("_BaseMap"), $"{slot} on his own set");
                Assert.AreEqual(own.Weaves, rig.worn[(int)slot].GetTextureScale("_DetailAlbedoMap").x, 1e-3f);
            }
            Assert.AreSame(plain.worn[(int)M.Jacket].GetTexture("_BaseMap"), rig.worn[(int)M.Jacket].GetTexture("_BaseMap"));
            Assert.Less(Far(rig).triangles.Length / 3, 4500);
            Assert.Less(rig.head.sharedMesh.triangles.Length / 3, 23000);
            Assert.AreEqual(plain.head.sharedMesh.bounds.max.y, rig.head.sharedMesh.bounds.max.y, 0.03f, "at the rider's height");
        }

        [Test]
        public void SecondTones([ValueSource(nameof(People))] RiderModel who)
        {
            var rig = View(RiderPeople.Of(who).Look).Rig;
            bool Toned(M slot) => rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.sharedMesh)
                .Any(m => m.uv2.Length > 0 && In(m, slot).Any(i => m.uv2[i].x > 0.5f));
            Assert.AreEqual(who == RiderModel.Local, Toned(M.Jacket), "navy over the local's chest");
            Assert.AreEqual(who == RiderModel.Local, Toned(M.Pants), "and his knees");
            foreach (var slot in new[] { M.Skin, M.Helmet, M.Goggles, M.Gloves }) Assert.IsFalse(Toned(slot), $"{slot}");
        }

        [Test]
        public void ARiderWhoIsNotThePlayerIsDressedFromHisPersonAlone([ValueSource(nameof(People))] RiderModel who)
        {
            var p = RiderPeople.Of(who);
            var view = View(p.Look);
            var rig = view.Rig;
            view.Wear(p);
            Assert.AreSame(rig, view.Rig, "built in his look: no second rig");
            ColorUtility.TryParseHtmlString(p.Outfit.Jacket, out var jacket);
            Assert.AreEqual((Color32)RiderKit.Worn(jacket), (Color32)rig.worn[(int)M.Jacket].GetColor("_BaseColor"));
            int lens = Lenses.Swatch(p.Lens);
            Assert.AreEqual(new Color32((byte)(lens >> 16), (byte)(lens >> 8), (byte)lens, 255),
                (Color32)rig.worn[(int)M.Goggles].GetColor("_BaseColor"));
        }

        [Test]
        public void HisHeadHidesInFirstPersonAndGoesWithHim([ValueSource(nameof(People))] RiderModel who)
        {
            var view = View(RiderPeople.Of(who).Look);
            view.FirstPerson = true;
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, view.Rig.head.shadowCastingMode);
            view.SetLook(RiderLook.Default);
            Assert.AreNotSame(RiderModels.HeadOf(who).Colour, view.Rig.worn[(int)M.Skin].GetTexture("_BaseMap"), "the rider's own again");
        }
    }
}
