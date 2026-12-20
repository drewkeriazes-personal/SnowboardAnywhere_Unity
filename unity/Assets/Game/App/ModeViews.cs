using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The time trial drawn by the ride scene's <see cref="TrialWorld"/>: the gates, the course and the ghost.</summary>
    sealed class TrialView : ITrialView
    {
        readonly TrialWorld _world;

        public TrialView(TrialWorld world) => _world = world;

        public void Show(Rider player)
        {
            _world.Player = player; // the ghost's lasting path rides under this rider
            _world.SetEnabled(true);
        }

        public void Hide() => _world.SetEnabled(false);
        public void ClearTracks() => _world.ClearTracks();
        public void Frame(TimeTrial trial, double dt) => _world.Frame(trial, dt);
    }

    /// <summary>Outrun drawn: the monsters (chase pose, big prints) and, caught, the eat sequence with the rider in its grip.</summary>
    sealed class OutrunView : IOutrunView
    {
        public Monsters Monsters { get; } = new Monsters();
        public MonsterEat Eat { get; } = new MonsterEat();
        readonly IGround _ground;
        readonly RideScene _scene;
        readonly Camera _cam;

        public OutrunView(IGround ground, RideScene scene, Camera cam)
        {
            _ground = ground;
            _scene = scene;
            _cam = cam;
        }

        public bool Eating => Eat.active;
        public bool Eaten => Eat.done;

        public void Caught(MonsterState m, double x, double y, double z) => Eat.Start(m, x, y, z);

        public void Frame(Outrun outrun, float dt) => Monsters.Update(outrun, _ground, dt, Eat.active ? Eat.monster : -1);

        public void DrawHeld(float dt)
        {
            if (!Eat.active) return;
            var v = Monsters.View(Eat.monster);
            if (v == null) return;
            Eat.Update(v, _ground, dt);
            var rider = _scene.RiderBody;
            if (rider.gameObject.activeSelf != Eat.riderShown) rider.gameObject.SetActive(Eat.riderShown);
            rider.SetPositionAndRotation(Eat.riderAt, v.root.rotation * Quaternion.Euler(0, 180, 0));
        }

        public bool AfterCamera()
        {
            if (!Eat.active) return false;
            Eat.PlaceCamera(_cam, _ground);
            return true;
        }

        public void Clear()
        {
            Eat.End();
            Monsters.Clear();
        }
    }
}
