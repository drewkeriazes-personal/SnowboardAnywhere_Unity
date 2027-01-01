using System;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// What the yeti does off duty, without UnityEngine: now and then a slow sip, a look over at whoever changed their
    /// jacket, a nod as you pass. One thing at a time with the mug: he never turns or nods while it is at his mouth.
    /// </summary>
    public sealed class LodgeManners
    {
        /// <summary>s: the first sip after you come in, and the least and most between two</summary>
        const float FirstSip = 5, Least = 13, Most = 22;
        /// <summary>s the mug takes up to his mouth, stays there, and takes down</summary>
        const float Raise = 1.7f, Drink = 1.5f, Lower = 1.6f;
        /// <summary>s before he looks over, the turn of his head, how long he looks, the turn back</summary>
        const float Notices = 0.35f, Turn = 0.7f, Looks = 1.6f, Back = 1.1f;
        /// <summary>s a nod takes, and the least between two, so a quick walk round the stops gets one</summary>
        const float NodTime = 0.9f, NodGap = 9;

        readonly Random _random;
        float _sipIn = FirstSip, _look = -1, _nod = -1, _sinceNod = NodGap;

        public LodgeManners(int seed) => _random = new Random(seed);

        /// <summary>0..1, the mug from his knee to his mouth</summary>
        public float Sip { get; private set; }
        /// <summary>0..1, his head from where it rests to the rider</summary>
        public float Glance { get; private set; }
        /// <summary>0..1..0, his head dipped</summary>
        public float Nod { get; private set; }

        /// <summary>a toast is on: he starts nothing of his own</summary>
        public bool Held { get; set; }
        /// <summary>neither drinking, looking over nor nodding</summary>
        public bool Free => Sip == 0 && _look < 0 && _nod < 0;

        /// <summary>something changed on the rider: he looks over, or keeps looking</summary>
        public void Notice()
        {
            if (Held) return;
            if (_look < 0) _look = 0;
            else if (_look > Notices + Turn) _look = Notices + Turn;
        }

        /// <summary>you went by</summary>
        public void Pass()
        {
            if (_sinceNod < NodGap || Sip > 0 || Held) return;
            (_nod, _sinceNod) = (0, 0);
        }

        public void Frame(float dt)
        {
            _sinceNod += dt;
            // a sip waits for his look and his nod to end, and once begun is never cut short
            bool waits = _sipIn > 0 && (_look >= 0 || _nod >= 0 || Held);
            _sipIn = waits ? Math.Max(_sipIn - dt, 1e-3f) : _sipIn - dt;
            float t = -_sipIn;
            Sip = t <= 0 ? 0 : Ease(t < Raise ? t / Raise : t < Raise + Drink ? 1 : 1 - (t - Raise - Drink) / Lower);
            if (t >= Raise + Drink + Lower) _sipIn = Least + (Most - Least) * (float)_random.NextDouble();

            if (_look >= 0 && Sip == 0) _look += dt;
            float on = _look - Notices, off = on - Turn - Looks;
            Glance = _look < 0 || on <= 0 ? 0 : Ease(off > 0 ? 1 - off / Back : on / Turn);
            if (off >= Back) _look = -1;

            if (_nod >= 0) _nod += dt;
            Nod = _nod < 0 ? 0 : (float)Math.Sin(Math.PI * Math.Min(1, _nod / NodTime));
            if (_nod >= NodTime) _nod = -1;
        }

        static float Ease(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }
    }
}
