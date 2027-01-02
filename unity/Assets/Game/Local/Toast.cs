using System;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>
    /// The local and the yeti raising their mugs to each other, without UnityEngine. One clock moves both, so the mugs are at the
    /// meeting point together: they look, raise, touch, drink and lower. It waits until neither is in the middle of something.
    /// </summary>
    public sealed class Toast
    {
        /// <summary>s: the first after you come in, and the least and most between two</summary>
        const float First = 9, Least = 50, Most = 70;
        /// <summary>s each part takes, in order</summary>
        const float Looks = 0.8f, Raises = 1.15f, Touches = 0.16f, Drinks = 1.25f, Holds = 1.5f, Lowers = 1.7f;
        const float Met = Looks + Raises, Parted = Met + Touches, AtMouth = Parted + Drinks, Done = AtMouth + Holds + Lowers;
        /// <summary>the mugs knock apart a little as they touch, a share of the way up</summary>
        const float Knock = 0.07f;

        readonly Random _random;
        float _in = First, _t = -1;

        public Toast(int seed) => _random = new Random(seed);

        /// <summary>due or under way: neither starts anything else</summary>
        public bool On => _t >= 0 || _in <= 0;
        /// <summary>0..1, their heads turned to each other</summary>
        public float Look { get; private set; }
        /// <summary>0..1, both mugs from where they rest to where they meet</summary>
        public float Raise { get; private set; }
        /// <summary>0..1, both mugs from there to the mouth, and back to where they rest</summary>
        public float Sip { get; private set; }
        /// <summary>the mugs touched in this frame</summary>
        public bool Clinked { get; private set; }

        /// <param name="free">neither is drinking, looking over or nodding</param>
        public void Frame(float dt, bool free)
        {
            Clinked = false;
            if (_t < 0)
            {
                _in -= dt;
                if (_in > 0 || !free) return;
                _t = 0;
            }
            bool before = _t < Met;
            _t += dt;
            Clinked = before && _t >= Met;
            float up = Ease((_t - Looks) / Raises), knock = Knock * Ease((_t - Met) / Touches);
            Sip = _t < AtMouth ? Ease((_t - Parted) / Drinks) : 1 - Ease((_t - AtMouth - Holds) / Lowers);
            Raise = _t < AtMouth ? (up - knock) * (1 - Sip) : 0;
            Look = Ease(_t / Looks) * (1 - Ease((_t - Parted) / Drinks));
            if (_t < Done) return;
            (_t, Look, Raise, Sip) = (-1, 0, 0, 0);
            _in = Least + (Most - Least) * (float)_random.NextDouble();
        }

        static float Ease(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }
    }
}
