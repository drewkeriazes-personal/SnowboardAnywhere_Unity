using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Collider = SnowboardAnywhere.Sim.Collider;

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

    /// <summary>
    /// Outrun drawn: the monsters (chase pose, big prints, the snow off their feet and the trees they snap) and, caught,
    /// the eat sequence with the rider in its grip; the trunks they snap and the eat's cues heard through the chase sounds
    /// (TS Monsters.onCrack and Eat.onSound).
    /// </summary>
    sealed class OutrunView : IOutrunView
    {
        public Monsters Monsters { get; }
        public MonsterEat Eat { get; }
        readonly TreeCracks _cracks = new TreeCracks();
        readonly IGround _ground;
        readonly Collider _trees;
        readonly RideScene _scene;
        readonly Camera _cam;
        readonly ChaseAudio _chase;

        /// <param name="trees">the trunks the monsters can snap (null: none)</param>
        /// <param name="chase">the chase sounds (null: silent)</param>
        public OutrunView(IGround ground, Collider trees, RideScene scene, Camera cam, ChaseAudio chase)
        {
            _ground = ground;
            _trees = trees;
            _scene = scene;
            _cam = cam;
            _chase = chase;
            Monsters = new Monsters(scene.Puffs);
            Eat = new MonsterEat(scene.Puffs, Monsters.group);
        }

        public bool Eating => Eat.active;
        public bool Eaten => Eat.done;

        public void Caught(MonsterState m, double x, double y, double z, bool gentle)
        {
            Eat.BoardMaterial = _scene.RiderBoard; // the board it spits out is the rider's
            Eat.Start(m, x, y, z, _scene.PlayerView, gentle);
        }

        public void Frame(Outrun outrun, float dt, double alpha)
        {
            int posing = Eat.active ? Eat.monster : -1;
            Monsters.Update(outrun.monsters, _ground, dt, posing, alpha);
            for (int n = _cracks.Frame(outrun.monsters, outrun.time, _trees, posing); n > 0; n--) _chase?.Crack();
            Monsters.PuffTrees(_cracks.Snapped, _ground);
        }

        public void DrawHeld(float dt)
        {
            Hear(); // the grab's roar, cued as it starts
            if (!Eat.active) return;
            var v = Monsters.View(Eat.monster);
            if (v == null) return;
            Eat.Update(v, _ground, dt);
            Hear();
            var rider = _scene.RiderBody;
            if (rider.gameObject.activeSelf != Eat.riderShown) rider.gameObject.SetActive(Eat.riderShown);
            rider.SetPositionAndRotation(Eat.riderAt, Eat.RiderFacing);
        }

        /// <summary>the eat's cues to their sounds (TS GameAudio's eatSound: the roar is the angry one)</summary>
        void Hear()
        {
            foreach (var cue in Eat.Cues)
            {
                if (cue == EatTimeline.Cue.Roar) _chase?.Roar(Roar.Angry);
                else if (cue == EatTimeline.Cue.Pop) _chase?.Pop();
                else if (cue == EatTimeline.Cue.Gulp) _chase?.Gulp();
                else if (cue == EatTimeline.Cue.Spit) _chase?.Spit();
                else if (cue == EatTimeline.Cue.Burp) _chase?.Burp();
                else _chase?.Sting();
            }
            Eat.Cues.Clear();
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
            _cracks.Clear();
        }
    }
}
