using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-305: the out of bounds easter egg's rules (modes/YetiEgg.ts without the view, sound and puffs). Ducking the
    /// boundary rope rolls 1 in 30 (OutOfBounds); on a hit `onWake` shows the toast and the Outrun yeti wakes BEHIND m back
    /// and chases on the Chill rubber band. It gives up after CHASE_TIME s, when left LOST m behind, when it catches you,
    /// on a lift, and the moment a real Outrun starts; `onEnd` gets the monsters to puff away. Its Outrun keeps no best.
    /// The dice roll once a frame (`update`); the chase runs on the fixed step (`step`). The driver also calls `sim.step`
    /// from Rider.OnStep, for the crumbs the yeti follows.
    /// </summary>
    public sealed class YetiEgg
    {
        /// <summary>the toast on a hit, word for word from the card</summary>
        public const string OOB_TOAST = "Bad boy, that's out of bounds.";
        const double BEHIND = 45, CHASE_TIME = 35, LOST = 220;
        static readonly OutrunConfig CHILL = new OutrunConfig { difficulty = OutrunDifficulty.chill, escape = Escape.endless };

        public readonly Outrun sim;
        public readonly OutOfBounds dice;
        /// <summary>what the last frame's move did</summary>
        public Crossed last = Crossed.none;
        /// <summary>times the yeti woke this session</summary>
        public int wakes;
        /// <summary>a hit: the toast (OOB_TOAST) and the wake roar</summary>
        public Action<string> onWake;
        /// <summary>the chase ended: puff the monsters away (sim.monsters, before they are cleared); `gaveUp` for the give-up roar</summary>
        public Action<Outrun, bool> onEnd;

        /// <param name="dice">null when the pack has no boundary</param>
        public YetiEgg(Outrun sim, OutOfBounds dice) { this.sim = sim; this.dice = dice; }

        /// <summary>the yeti is out</summary>
        public bool on => sim.active;

        /// <summary>
        /// Once a frame. `outrun`: a real Outrun run is on (no rolls, and an egg chase ends); `live` false (frozen, a detached
        /// camera, the rope hidden) only tracks the position.
        /// </summary>
        public void update(Rider rider, double dt, bool outrun, bool frozen, bool onLift, bool live = true)
        {
            bool roll = live && !outrun && !frozen && !onLift;
            last = dice != null ? dice.update(rider.X, rider.Y, dt, roll) : Crossed.none;
            if (last == Crossed.hit) wake(rider);
            if (!sim.active) return;
            if (outrun || frozen || onLift) end();
        }

        /// <summary>the chase's fixed step of `dt` s, after the rider's; on a lift it ends</summary>
        public void step(Rider rider, double dt, bool onLift)
        {
            if (!sim.active) return;
            if (onLift) { end(); return; }
            sim.update(dt, rider, null);
            if (sim.phase == OutrunPhase.caught) { end(); return; }
            if (sim.time > CHASE_TIME || sim.dist > LOST) end(true);
        }

        void wake(Rider rider)
        {
            onWake?.Invoke(OOB_TOAST);
            sim.startChase(CHILL, rider, BEHIND);
            wakes++;
        }

        /// <summary>gone in a cloud of snow (Outrun starting, Restart, Quit, a map pick, or it is done)</summary>
        public void end(bool gaveUp = false)
        {
            if (!sim.active) return;
            onEnd?.Invoke(sim, gaveUp);
            sim.stop();
        }

        /// <summary>a teleport (the map, a respawn): no crossing from the old spot, and the yeti is left behind</summary>
        public void moved() { dice?.reset(); end(); }
    }
}
