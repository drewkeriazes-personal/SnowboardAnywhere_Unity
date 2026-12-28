using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The look on the shipped rig and view: the default look builds today's head and hands, each piece builds its own
    /// shape in an existing material, a gear change keeps the look, the same look does not rebuild, and a change mid-crash
    /// starts the new rig with no tumble.
    /// </summary>
    public sealed class RiderLookRigTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderRig Rig(RiderLook look)
        {
            var root = new GameObject("look check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, Discipline.Board, look);
            made.Add(rig.head.sharedMesh); made.Add(rig.core.sharedMesh); made.Add(Limbs(rig));
            return rig;
        }

        RiderView View()
        {
            var root = new GameObject("look view");
            made.Add(root);
            return new RiderView(root.transform);
        }

        /// <summary>the code-built body, which these numbers are of</summary>
        static readonly RiderLook Original = RiderLook.Default.WithModel(RiderModel.Original);

        static RiderLook Pieces(HeadPiece head, HandPiece hands) => new RiderLook(head, hands, model: RiderModel.Original);

        static Mesh Limbs(RiderRig rig) => rig.body.Find("body limbs").GetComponent<SkinnedMeshRenderer>().sharedMesh;

        [Test]
        public void NoLookIsTheDefaultModel()
        {
            Assert.AreEqual(RiderModel.V4, Rig(null).Look.Model);
            Assert.AreEqual(RiderLook.Default, View().Rig.Look, "a view no look was set on");
        }

        [Test]
        public void OriginalsPlainHead()
        {
            var b = Rig(Original);
            // the neck tube, the head sphere, the helmet half sphere and the goggles
            Assert.Greater(b.head.sharedMesh.GetTriangles((int)M.Helmet).Length, 0, "the helmet");
            Assert.AreEqual(0, b.head.sharedMesh.GetTriangles((int)M.Jacket).Length, "no hood");
        }

        [Test]
        public void EachPieceBuilds()
        {
            var counts = new HashSet<int>();
            foreach (HeadPiece h in System.Enum.GetValues(typeof(HeadPiece)))
            {
                var mesh = Rig(Pieces(h, HandPiece.Gloves)).head.sharedMesh;
                counts.Add(mesh.vertexCount);
                Assert.Greater(mesh.GetTriangles((int)M.Goggles).Length, 0, $"{h}: the goggles stay on");
                int jacket = mesh.GetTriangles((int)M.Jacket).Length, helmet = mesh.GetTriangles((int)M.Helmet).Length, gloves = mesh.GetTriangles((int)M.Gloves).Length;
                switch (h)
                {
                    case HeadPiece.Helmet: case HeadPiece.Beanie: Assert.Greater(helmet, 0, $"{h} in the helmet colour"); break;
                    case HeadPiece.Hood: Assert.Greater(jacket, 0, "the hood in the jacket"); Assert.AreEqual(0, helmet); break;
                    case HeadPiece.Bare: Assert.Greater(gloves, 0, "the gaiter in the gloves colour"); Assert.AreEqual(0, helmet); break;
                }
            }
            Assert.AreEqual(4, counts.Count, "four different heads");
            float gloveTips = Fingertips(Rig(Original));
            float mittTips = Fingertips(Rig(Pieces(HeadPiece.Helmet, HandPiece.Mitts)));
            Assert.Greater(mittTips, gloveTips + 0.01f, "mitts are fatter at the fingers");
        }

        /// <summary>
        /// the width across the right hand's fingertip ring (the gloves submesh's lowest 2 cm on +x); the whole mesh's bounds
        /// are the baggy pants' and the boots', not the hands'
        /// </summary>
        static float Fingertips(RiderRig rig)
        {
            var m = Limbs(rig);
            var v = m.vertices;
            var hand = new List<Vector3>();
            foreach (int i in new HashSet<int>(m.GetTriangles((int)M.Gloves))) if (v[i].x > 0) hand.Add(v[i]);
            float low = float.MaxValue, lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in hand) low = Mathf.Min(low, p.y);
            foreach (var p in hand)
                if (p.y < low + 0.02f) { lo = Mathf.Min(lo, p.x); hi = Mathf.Max(hi, p.x); }
            return hi - lo;
        }

        [Test]
        public void GearChangeKeepsTheLookAndTheSameLookDoesNotRebuild()
        {
            var view = View();
            var beanie = new RiderLook(HeadPiece.Beanie, HandPiece.Mitts);
            view.SetLook(beanie);
            var rig = view.Rig;
            view.SetLook(new RiderLook(HeadPiece.Beanie, HandPiece.Mitts));
            Assert.AreSame(rig, view.Rig, "the same look keeps the rig");
            var r = new Rider(new PlaneGround(0), null);
            r.Reset(0, 0, 0);
            r.Discipline = Discipline.Ski;
            view.Update(r, 1 / 60f, false, false);
            Assert.AreNotSame(rig, view.Rig, "skis rebuilt the rig");
            Assert.AreEqual(beanie, view.Rig.Look, "with the beanie still on");
        }

        [Test]
        public void LookChangeMidCrashResetsTheTumble()
        {
            var r = new Rider(new PlaneGround(10), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            var view = View();
            view.Tumble.random = new System.Random(3).NextDouble;
            view.Update(r, 1 / 60f, false, false);
            r.Vy = 15;
            r.Crash(1.3);
            view.Update(r, 1 / 60f, false, false);
            Assert.IsTrue(view.Tumble.active);
            view.SetLook(new RiderLook(HeadPiece.Hood, HandPiece.Gloves));
            Assert.IsFalse(view.Tumble.active, "the new rig has no tumble on the old bones");
            view.Update(r, 1 / 60f, false, false);
            Assert.IsTrue(view.Tumble.active, "the crash starts again on the new rig");
        }
    }
}
