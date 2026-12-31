using System;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// The bookkeeping of one lane of track: a ring of <see cref="Max"/> section slots, which slot each new section joins
    /// (a gap starts a new stroke), how long each has aged and how far the snow has filled it back in. The lane's view
    /// (TrackLane) owns the vertices; this says which slot to shape and how full it is. Several writers can share one
    /// ring (the other riders): each joins its own last section through <see cref="JoinAfter"/>.
    /// </summary>
    public sealed class TrackRing
    {
        public const int Max = 6000;
        /// <summary>s until the snow has filled a track back in in clear weather</summary>
        public const float Fade = 600;
        /// <summary>each frame re-shapes 1 / Slices of the ring, so a section is re-shaped about twice a second at 60 fps</summary>
        const int Slices = 30;

        readonly float[] _age = new float[Max];
        /// <summary>per slot: the ride recording's clock as its section was laid (s)</summary>
        readonly double[] _at = new double[Max];
        /// <summary>per slot: the slot whose section joined it (-1: none), so overwriting it can break that join</summary>
        readonly int[] _next = new int[Max];
        int _head, _count, _lastSlot = -1, _cursor, _newest;

        public TrackRing()
        {
            for (int i = 0; i < Max; i++) { _age[i] = 1e9f; _next[i] = -1; }
        }

        /// <summary>sections laid since the ring was made: section n sits in slot n % Max until it is overwritten</summary>
        public long Laid { get; private set; }

        /// <summary>
        /// the slot whose section joined the one <see cref="Lay"/> is overwriting (-1: none): its joining quads must break,
        /// as they would join the new section
        /// </summary>
        public int Orphaned { get; private set; } = -1;

        /// <summary>
        /// the next section joins section <paramref name="after"/> (a <see cref="Laid"/> count an earlier section had), or
        /// starts a stroke when that is -1 or already overwritten
        /// </summary>
        public void JoinAfter(long after) => _lastSlot = after >= 0 && Laid - after < Max ? (int)(after % Max) : -1;

        /// <summary>the ride recording's clock now (s), which stamps each section laid; it never runs back past one still shown</summary>
        public double Now;

        /// <summary>
        /// the <see cref="Laid"/> count as it was at `time` on the recording's clock: the sections from there on came later. A
        /// lane has them in that order
        /// </summary>
        public long LaidBy(double time)
        {
            long lo = Laid - _count, hi = Laid;
            while (lo < hi)
            {
                long m = (lo + hi) / 2;
                if (_at[m % Max] <= time) lo = m + 1; else hi = m;
            }
            return lo;
        }

        /// <summary>the sections from count `from` on never were: laid again at `time`, so the order holds, and the next starts a stroke</summary>
        public void Undo(long from, double time)
        {
            for (long n = from; n < Laid; n++) _at[n % Max] = time;
            Gap();
        }

        /// <summary>sections laid and not yet overwritten</summary>
        public int Count => _count;

        /// <summary>the next section starts a new stroke</summary>
        public void Gap() => _lastSlot = -1;

        /// <summary>
        /// Start a section in the head slot, `fill` 0..1 how deep it starts (less than 1 at a rock edge); the caller shapes
        /// that slot, then calls <see cref="Commit"/>. Returns the slot.
        /// </summary>
        public int Lay(float fill)
        {
            _age[_head] = Fade * (1 - fill);
            _at[_head] = Now;
            _newest = _head;
            Orphaned = _next[_head];
            _next[_head] = -1;
            return _head;
        }

        /// <summary>the section Lay started is laid: returns the slot it joins (-1 starts a stroke) and moves the head on</summary>
        public int Commit()
        {
            int joined = _lastSlot;
            if (joined >= 0) _next[joined] = _head;
            _lastSlot = _head;
            _head = (_head + 1) % Max;
            Laid++;
            _count = Math.Min(Max, _count + 1);
            return joined;
        }

        /// <summary>0..1 how much of slot s's dent is left: it fills in over Fade, and the oldest fade so the overwrite is no pop</summary>
        // ring age counts from the newest, not the head: a full ring's head is its oldest, yet Lay shapes the head as new
        public float Fill(int s)
        {
            float ringAge = (float)((_newest - s + Max) % Max) / Max;
            return Math.Max(0, 1 - _age[s] / Fade) * (1 - ringAge * ringAge);
        }

        /// <summary>age every section by `aged` s (dt times the fill rate); false when the ring is empty</summary>
        public bool Age(float aged)
        {
            if (_count == 0) return false;
            for (int s = 0; s < _count; s++) _age[s] += aged;
            return true;
        }

        /// <summary>how many slots a frame re-shapes</summary>
        public int SliceSize => (_count + Slices - 1) / Slices;

        /// <summary>the next slot to re-shape; `lapped` when the cursor went back to slot 0</summary>
        public int NextToShape(out bool lapped)
        {
            lapped = _cursor >= _count;
            if (lapped) _cursor = 0;
            return _cursor++;
        }

        /// <summary>every section gone (ages are not reset: a slot is aged afresh when it is laid)</summary>
        public void Clear()
        {
            _count = 0; _head = 0; _lastSlot = -1; _cursor = 0; Orphaned = -1;
            for (int i = 0; i < Max; i++) _next[i] = -1;
            Laid = (Laid / Max + 2) * Max; // every earlier count is stale, and slot Laid % Max is the head again
        }
    }
}
