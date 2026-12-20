using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The out of bounds yeti heard through the chase sounds (TS modes/YetiEgg.ts's chase calls): the wake roar, its
    /// footfalls and the trunks it snaps, panned at it, and the give-up roar. TS never runs the chase's update for it, so
    /// it brings no heartbeat, stages or drums. Plain C#, so dotnet tests drive it.
    /// </summary>
    sealed class YetiSounds
    {
        readonly ChaseAudio _chase;
        readonly Collider _trees;
        readonly TreeCracks _cracks = new TreeCracks();

        /// <param name="chase">the chase sounds (null: silent)</param>
        /// <param name="trees">the trunks it can snap (null: none)</param>
        public YetiSounds(ChaseAudio chase, Collider trees)
        {
            _chase = chase;
            _trees = trees;
        }

        public void Woke() => _chase?.Roar(Roar.Wake);

        /// <summary>the trunks it snapped in the last <see cref="Frame"/>, for their snow puffs</summary>
        public IReadOnlyList<(double x, double y, double monsterZ)> Snapped => _cracks.Snapped;

        /// <summary>
        /// after the egg's frame: this frame's footfalls, the trunks it snapped and where it is. The sim's events are
        /// cleared once heard, so an end before the next update (a lift, a teleport) never hears them twice.
        /// </summary>
        public void Frame(Outrun sim)
        {
            foreach (var e in sim.events)
                if (e.kind == OutrunEventKind.footfall && e.m != null) _chase?.Footfall(e.m.dist);
            sim.events.Clear();
            for (int n = _cracks.Frame(sim.monsters, sim.time, _trees); n > 0; n--) _chase?.Crack();
            if (sim.nearest != null) _chase?.SetMonster(sim.nearest);
        }

        /// <summary>
        /// the egg ended (before its sim stops): the ending frame's footfalls still heard (TS plays them before its end
        /// checks), and the give-up roar when it gave up
        /// </summary>
        public void Ended(Outrun sim, bool gaveUp)
        {
            Frame(sim);
            _cracks.Clear();
            if (gaveUp) _chase?.Roar(Roar.GiveUp);
        }
    }
}
