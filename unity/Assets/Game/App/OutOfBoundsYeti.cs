using System;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The out of bounds yeti in the ride (port of game/src/modes/YetiEgg.ts; the rules are the sim's <see cref="YetiEgg"/>):
    /// not a mode, a roll on ducking the boundary rope in any of them. On a hit the toast says so and the Outrun yeti chases
    /// on its own sim, drawn by its own <see cref="Monsters"/> and gone in a cloud of snow when it ends (TS shares Outrun's
    /// and clears them; a second hidden set is cheap here and keeps the two apart). Its sim samples the rider's steps for
    /// the crumbs it follows; it is heard through <see cref="YetiSounds"/>.
    /// </summary>
    sealed class OutOfBoundsYeti
    {
        /// <summary>TS YetiEgg.wake's toast time</summary>
        const int ToastMs = 3500;

        public readonly YetiEgg egg;
        public readonly Monsters monsters;
        readonly IGround ground;
        readonly YetiSounds sounds;
        readonly RideSteps steps;

        /// <param name="boundary">the pack's rope (null: no boundary, so it never wakes); RideSettings sets its odds</param>
        /// <param name="chase">the chase sounds it is heard through (null: silent)</param>
        /// <param name="puffs">the bursts its snow and its exit cloud go into (null: none)</param>
        public OutOfBoundsYeti(RideSession ride, Boundary boundary, string slug, ISaveStore store, Action<string, int> toast,
            ChaseAudio chase = null, PuffRing puffs = null)
        {
            monsters = new Monsters(puffs);
            ground = ride.Ground;
            sounds = new YetiSounds(chase, ride.Colliders.Collider);
            var sim = new Outrun(ride.Ground, ride.Pack.Features, slug, NoLifts.Instance, store);
            egg = new YetiEgg(sim, boundary != null ? new OutOfBounds(boundary) : null);
            egg.onWake = text => { toast(text, ToastMs); sounds.Woke(); };
            egg.onEnd = (s, gaveUp) => { sounds.Ended(s, gaveUp); monsters.PuffAway(s.monsters); monsters.Clear(); };
            // the session lives as long as the app, so these are never removed
            steps = ride.Steps;
            ride.Rider.OnStep += () => sim.step(ride.Rider);
            steps.Stepped += () => egg.step(ride.Rider, Tuning.Step, steps.OnLift);
        }

        /// <summary>
        /// once a ride frame, after the modes (TS Modes.update): <paramref name="outrun"/> a real Outrun run is on;
        /// <paramref name="onLift"/> carried on a lift (the egg ends); <paramref name="live"/> false (the free camera off the
        /// rider, the rope hidden) only tracks the position; <paramref name="frozen"/> (a replay or rewind) ends a chase. It
        /// has moved already, on the ride's steps.
        /// </summary>
        public void Frame(Rider rider, double dt, bool outrun, bool onLift, bool live, bool frozen = false)
        {
            egg.update(rider, dt, outrun, frozen, onLift, live);
            if (!egg.on) return;
            monsters.Update(egg.sim.monsters, ground, (float)dt, alpha: steps.Alpha);
            sounds.Frame(egg.sim);
            monsters.PuffTrees(sounds.Snapped, ground);
            egg.sim.clearNews();
        }
    }
}
