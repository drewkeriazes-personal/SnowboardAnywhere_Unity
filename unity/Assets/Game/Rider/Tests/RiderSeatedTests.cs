using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The rider seated on a lift through the shipped RiderView (TS RiderView.update with `seated`): facing the heading
    /// with the hips at the seat and the thighs out ahead (the legs by FK), no lean, the board hung from the front foot,
    /// no tumble for a crash flag; the board hidden while stowed in a gondola; and off the seat the board back under the
    /// bindings with the boots pinned to it.
    /// </summary>
    public sealed class RiderSeatedTests
    {
        const float Dt = 1 / 60f;
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        RiderView View()
        {
            var root = new GameObject("seated check");
            made.Add(root);
            return new RiderView(root.transform);
        }

        /// <summary>a rider on a chair as LiftRide.place leaves them: on the ground flag, world up, heading up the line</summary>
        static Rider Carried(double heading)
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Reset(0, 0, heading);
            r.Z = 30;
            r.OnGround = true;
            r.LateralG = 0.8; // left over from the last turn: the seat leans nowhere
            return r;
        }

        static void Draw(RiderView v, Rider r, bool seated, int frames)
        {
            for (int i = 0; i < frames; i++) v.Update(r, Dt, false, false, seated);
        }

        static Vector3 Ahead(double heading) => new Vector3(Mathf.Sin((float)heading), 0, Mathf.Cos((float)heading));

        [Test]
        public void SeatedFacesTheHeadingWithTheThighsOutAhead()
        {
            const double heading = 1.1;
            var r = Carried(heading);
            var v = View();
            Draw(v, r, true, 90);
            var ahead = Ahead(heading);
            Assert.That(Vector3.Dot(v.Rig[B.Hips].rotation * Vector3.forward, ahead), Is.GreaterThan(0.95f), "the chest faces up the line");
            float hips = v.Rig[B.Hips].position.y - v.Group.position.y;
            Assert.That(hips, Is.EqualTo(0.42f).Within(0.02f), "the hips at the seat (TS P.seated)");
            foreach (var knee in new[] { B.LeftLeg, B.RightLeg })
            {
                var thigh = v.Rig[knee].position - v.Rig[B.Hips].position;
                Assert.That(Vector3.Dot(thigh, ahead), Is.GreaterThan(0.3f), $"{knee}: the knee out ahead");
                Assert.That(Mathf.Abs(thigh.y), Is.LessThan(0.15f), $"{knee}: the thigh about level");
            }
            Assert.That(v.LeanAngle, Is.EqualTo(0).Within(1e-3f), "no lean on a chair");
            Assert.AreEqual(0, v.FootGap, "the feet are FK's");
            float hung = Vector3.Distance(v.Rig.ankleL.position, v.Rig[B.LeftFoot].position);
            Assert.That(hung, Is.LessThan(1e-3f), "the board hangs from the front foot");
        }

        [Test]
        public void ACrashFlagOnTheSeatIsNoTumble()
        {
            var r = Carried(0);
            var v = View();
            r.Crashed = 1;
            Draw(v, r, true, 5);
            Assert.False(v.Tumble.active, "seated, never the ragdoll");
        }

        [Test]
        public void AStowedBoardIsHidden()
        {
            var r = Carried(0);
            var v = View();
            v.BoardStowed = true;
            Draw(v, r, true, 1);
            Assert.False(v.Rig.board.gameObject.activeSelf, "in the gondola's rack");
            v.BoardStowed = false;
            Draw(v, r, false, 1);
            Assert.True(v.Rig.board.gameObject.activeSelf, "on the feet again");
        }

        [Test]
        public void OffTheSeatTheBoardGoesBackUnderTheBindings()
        {
            var r = Carried(0);
            var v = View();
            var rest = v.Rig.carriers[0].localPosition;
            Draw(v, r, true, 30);
            Assert.That(Vector3.Distance(v.Rig.carriers[0].localPosition, rest), Is.GreaterThan(0.05f), "hung from the foot while seated");
            r.Z = 0;
            Draw(v, r, false, 1);
            Assert.That(Vector3.Distance(v.Rig.carriers[0].localPosition, rest), Is.LessThan(1e-4f), "back at rest");
            Assert.That(v.FootGap, Is.LessThan(0.02f), "the boots pinned to the bindings");
        }
    }
}
