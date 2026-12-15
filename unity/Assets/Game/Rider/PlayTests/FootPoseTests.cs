using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.TestTools;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody.PlayTests
{
    /// <summary>
    /// The rider drawn on foot, in play mode, through the shipped RiderView and the FootSteps the bootprints come from:
    /// one sim frame per played frame on a plane, unstrapping, walking and strapping back in.
    /// </summary>
    public sealed class FootPoseTests
    {
        const double Dt = 1 / 60.0;
        /// <summary>the boot's sole centre ahead of the ankle (m, RiderView's SOLE_FWD)</summary>
        const float SoleFwd = 0.06f;
        GameObject _root;
        Rider _rider;
        RiderView _view;
        readonly List<Plant> _prints = new List<Plant>();
        readonly Sim.Input _input = new Sim.Input();

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.Destroy(_root);
            _prints.Clear();
            _input.Tuck = false;
        }

        /// <summary>on a flat groomer, or off-piste on powdercheck's powder day (new snow, fresh, 10 am)</summary>
        void Build(Discipline gear = Discipline.Board, bool powder = false)
        {
            var ground = new PlaneGround(0);
            _rider = new Rider(ground, null) { Discipline = gear };
            _rider.Surface.Groomed = powder ? 0 : 1;
            if (powder)
            {
                _rider.SnowWorld.newSnow = 1;
                _rider.SnowWorld.day = SnowDay.fresh;
                _rider.SnowWorld.hour = 10;
            }
            _rider.Reset(0, 0, 0);
            _rider.Z = ground.groundHeight(0, 0);
            _root = new GameObject("foot check");
            _view = new RiderView(_root.transform) { Ground = ground };
            _view.Steps = new FootSteps((x, y) => ground.groundHeight(x, y)) { onPlant = (p, sink) => _prints.Add(p) };
            Step();
        }

        void Step()
        {
            _rider.Update(Dt, _input);
            _rider.ApplyRenderPose();
            _view.Update(_rider, (float)Dt, false, false);
            _rider.RestoreSimPose();
        }

        /// <summary>the board key, then frames until the strap (in or out) is done</summary>
        void Strap()
        {
            Assert.That(_rider.ToggleBoard(), Is.EqualTo(""), "the strap starts");
            for (int i = 0; i < 120 && _rider.StrapState != StrapState.None; i++) Step();
            Assert.That(_rider.StrapState, Is.EqualTo(StrapState.None), "the strap finished");
        }

        Vector3 Sole(int side)
        {
            var foot = _view.Rig[side == 0 ? B.LeftFoot : B.RightFoot];
            return foot.position - foot.rotation * RigMath.V(0, RiderRig.ANKLE_H, SoleFwd);
        }

        [UnityTest]
        public IEnumerator EachBootComesDownOnItsPrintWhileWalking()
        {
            Build();
            Assert.That(_rider.ToggleBoard(), Is.EqualTo(""), "the unstrap starts");
            _input.Tuck = true; // walk on as soon as the boots are off
            int checkedPrints = 0;
            for (int i = 0; i < 240; i++)
            {
                int before = _prints.Count;
                Step();
                for (int k = before; k < _prints.Count; k++)
                {
                    var p = _prints[k];
                    var at = WorldFrame.ToUnity(p.x, p.y, 0);
                    var sole = Sole(p.side);
                    float off = new Vector2(sole.x - at.x, sole.z - at.z).magnitude;
                    string side = p.side == 0 ? "left" : "right";
                    Assert.That(off, Is.LessThan(0.01f), $"frame {i}: the {side} boot is {off:F3} m off its print");
                    checkedPrints++;
                }
                yield return null;
            }
            Assert.That(_rider.IsOnFoot, Is.True, "walking");
            Assert.That(checkedPrints, Is.GreaterThan(6), "the unstrap's two step-offs and the walk's prints were laid");
            Assert.That(_view.FootGap, Is.LessThan(0.01f), "both legs reach their feet");
        }

        [Test]
        public void AnUnstrappedRiderStandsOnTheSnowWithTheBoardCarried()
        {
            Build();
            Strap();
            for (int i = 0; i < 30; i++) Step();
            float snow = WorldFrame.ToUnity(_rider.X, _rider.Y, _view.Ground.groundHeight(_rider.X, _rider.Y)).y;
            for (int s = 0; s < 2; s++)
            {
                var binding = s == 0 ? _view.Rig.ankleL : _view.Rig.ankleR;
                var ankle = _view.Rig[s == 0 ? B.LeftFoot : B.RightFoot].position;
                Assert.That(Vector3.Distance(ankle, binding.position), Is.GreaterThan(0.1f), $"boot {s} is out of its binding");
                Assert.That(Mathf.Abs(Sole(s).y - snow), Is.LessThan(0.03f), $"boot {s} stands on the snow");
            }
            Assert.That(_view.Rig[B.Hips].position.y - snow, Is.GreaterThan(0.8f), "standing up");
            Assert.That(_view.Rig.board.position.y - snow, Is.GreaterThan(0.4f), "the board is off the snow, carried");
        }

        /// <summary>TS powdercheck's on-foot check: in deep powder the soles sit down by the whole boot sink, under the snow</summary>
        [Test]
        public void OnFootInPowderTheBootsSitDownByTheBootSink()
        {
            Build(powder: true);
            Strap();
            for (int i = 0; i < 120; i++) Step();
            Assume.That(_rider.Snow.depth, Is.GreaterThanOrEqualTo(0.1), "deep enough for the whole sink");
            float snow = WorldFrame.ToUnity(_rider.X, _rider.Y, 0).y;
            for (int s = 0; s < 2; s++)
                Assert.That(snow - Sole(s).y, Is.EqualTo((float)_rider.Sink).Within(0.01f), $"boot {s} is down by the boot sink");
            Assert.That(_view.SnowCover, Is.GreaterThan(0.9f), "the boots are under the snow");
        }

        [Test]
        public void StrappingBackInPutsTheBootsOnTheBindings()
        {
            Build();
            Strap();
            for (int i = 0; i < 30; i++) Step();
            Strap();
            Step();
            Assert.That(_view.FootGap, Is.LessThan(0.01f), "the boots are on the bindings");
            Assert.That(_view.Rig.board.localPosition.magnitude, Is.LessThan(0.01f), "the board is back under the rider");
        }

        [Test]
        public void TheSkierCarriesBothPolesInTheFreeHand()
        {
            Build(Discipline.Ski);
            Strap();
            for (int i = 0; i < 30; i++) Step();
            Assert.That(_view.Rig.poleR.parent, Is.SameAs(_view.Rig[B.LeftHand]), "the right pole is in the left hand");
            Assert.That(_view.Rig.poleL.parent, Is.SameAs(_view.Rig[B.LeftHand]));
            float snow = WorldFrame.ToUnity(_rider.X, _rider.Y, 0).y;
            Assert.That(_view.Rig.board.position.y - snow, Is.GreaterThan(1.2f), "the skis are up on the shoulder");
            Strap();
            Step();
            Assert.That(_view.Rig.poleR.parent, Is.SameAs(_view.Rig[B.RightHand]), "the pole is back in its own hand");
            Assert.That(_view.FootGap, Is.LessThan(0.01f), "the boots are in the bindings");
        }
    }
}
