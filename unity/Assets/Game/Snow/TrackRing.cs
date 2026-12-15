using System;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// The bookkeeping of one lane of track: a ring of <see cref="Max"/> section slots, which slot each new section joins
    /// (a gap starts a new stroke), how long each has aged and how far the snow has filled it back in. The lane's view
    /// (TrackLane) owns the vertices; this says which slot to shape and how full it is.
    /// </summary>
    public sealed class TrackRing
    {
        public const int Max = 6000;
        /// <summary>s until the snow has filled a track back in in clear weather</summary>
        public const float Fade = 600;
        /// <summary>each frame re-shapes 1 / Slices of the ring, so a section is re-shaped about twice a second at 60 fps</summary>
        const int Slices = 30;

        readonly float[] _age = new float[Max];
        int _head, _count, _lastSlot = -1, _cursor, _newest;

        public TrackRing()
        {
            for (int i = 0; i < Max; i++) _age[i] = 1e9f;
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
            _newest = _head;
            return _head;
        }

        /// <summary>the section Lay started is laid: returns the slot it joins (-1 starts a stroke) and moves the head on</summary>
        public int Commit()
        {
            int joined = _lastSlot;
            _lastSlot = _head;
            _head = (_head + 1) % Max;
            _count = Math.Min(Max, _count + 1);
            return joined;
        }

        /// <summary>
        /// 0..1 how much of slot s's dent is left: it fills in over Fade, and the oldest fade so the overwrite is no pop.
        /// Ring age counts from the newest section, not the head: the section being laid is shaped while the head still
        /// points at it, and once the ring is full the head between lays is the oldest.
        /// </summary>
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
            _count = 0; _head = 0; _lastSlot = -1; _cursor = 0;
        }
    }
}
