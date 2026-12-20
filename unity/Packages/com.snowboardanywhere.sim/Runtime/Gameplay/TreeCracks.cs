using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The trunks an Outrun monster bounds past, each heard snapping once (port of the crack check in
    /// game/src/world/Monster.ts Monsters.update): a monster faster than 3 m/s, not riding a lift and not held by the eat
    /// sequence, within 1.2 m of a trunk (rocks don't snap), at most once a trunk per 20 s of the run. TS keeps the
    /// cooldowns across runs, and a run's clock starts at 0, so a trunk cracked late in one run stayed silent through the
    /// next; <see cref="Clear"/> drops them when the monsters go.
    /// </summary>
    public sealed class TreeCracks
    {
        const double Reach = 1.2, MinSpeed = 3, Cooldown = 20;
        /// <summary>TS clears the cooldowns past this many trunks</summary>
        const int MaxKept = 400;
        const int Trunk = 0;

        readonly Dictionary<long, double> _cracked = new Dictionary<long, double>();
        readonly List<float[]> _near = new List<float[]>();

        /// <summary>
        /// the trunks that snap this frame (0 or more) at <paramref name="time"/> into the run (Outrun.time);
        /// <paramref name="posing"/> is the monster the eat holds, -1 none
        /// </summary>
        public int Frame(IReadOnlyList<MonsterState> monsters, double time, Collider collider, int posing = -1)
        {
            if (collider == null) return 0;
            int cracks = 0;
            foreach (var m in monsters)
            {
                if (m.id == posing || m.mode == MonsterMode.lift || !(m.speed > MinSpeed)) continue;
                foreach (var c in collider.near(m.x, m.y, Reach, _near))
                {
                    if (c[5] != Trunk) continue;
                    long key = JsRound(c[0] * 10) * 100003 + JsRound(c[1] * 10);
                    if ((_cracked.TryGetValue(key, out var at) ? at : -99) > time - Cooldown) continue;
                    _cracked[key] = time;
                    cracks++;
                }
            }
            if (_cracked.Count > MaxKept) _cracked.Clear();
            return cracks;
        }

        /// <summary>the run is over: the next one hears every trunk again</summary>
        public void Clear() => _cracked.Clear();

        static long JsRound(double x) => (long)Math.Floor(x + 0.5);
    }
}
