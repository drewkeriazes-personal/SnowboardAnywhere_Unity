using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Tests
{
    /// <summary>a sim rider on TS's test plane (falling north at `deg`), as the cameras' target; Tick rides it straight</summary>
    sealed class PlaneTarget : ICameraTarget
    {
        readonly PlaneGround plane;
        readonly Sim.Input input = new Sim.Input();
        public Rider Rider { get; }
        public bool Tuck { get; set; }
        public bool OnLift => false;
        public bool LiftAirborne => false;

        public PlaneTarget(double deg = 15)
        {
            plane = new PlaneGround(deg);
            Rider = new Rider(plane, null);
            Rider.Reset(0, 0, 0);
        }

        public void Tick(float dt)
        {
            input.Tuck = Tuck;
            Rider.Update(dt, input);
        }

        public bool Eye(out Vector3 eye)
        {
            eye = default;
            return false;
        }

        public double GroundHeight(double x, double y) => plane.groundHeight(x, y);
        public double BumpAt(double x, double y) => 0;

        public bool Absorb(double x, double y, out double z, out double vz, out double weight)
        {
            z = vz = weight = 0;
            return false;
        }
    }
}
