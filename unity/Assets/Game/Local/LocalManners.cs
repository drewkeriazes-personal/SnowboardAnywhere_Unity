using System;

namespace SnowboardAnywhere.Game.Local
{
    /// <summary>
    /// What the local does with himself, without UnityEngine: he blinks, drinks, types in bursts and leans back to look, or takes
    /// strokes along a board and stops to check them, and looks over when you change something. All are shares 0..1 that
    /// <see cref="LocalView"/>'s owner puts on his body.
    /// </summary>
    public sealed class LocalManners
    {
        const float BlinkTime = 0.17f, BlinkLeast = 1.8f, BlinkMost = 5.5f;
        /// <summary>s before he looks over, the turn of his head, how long he looks, the turn back</summary>
        const float Notices = 0.3f, Turn = 0.55f, Looks = 1.7f, Back = 0.9f;
        const float SipFirst = 20, SipLeast = 17, SipMost = 27, Raise = 1.1f, Drink = 1.2f, Lower = 1.3f;
        /// <summary>s he takes to change what his hands are at, and a stroke along the board and back</summary>
        const float Shift = 0.28f;
        /// <summary>and to lift his tool: off the board before his eyes are (s)</summary>
        const float LiftShift = 0.17f;
        const float WaxTime = 4.2f, TurnTime = 1.3f;
        const float SmileComes = 0.2f, SmileGoes = 1.1f;
        /// <summary>strokes before he lifts the tool and looks his work over, and for how long (s)</summary>
        const int Strokes = 4;
        const float Checks = 2.6f;

        enum Job { Type, Mouse, Think }

        readonly Random _random;
        readonly LocalScene _scene;
        Job _job = Job.Type;
        float _blinkIn = 1, _look = -1, _sipIn = SipFirst, _jobLeft = 5, _work;

        public LocalManners(LocalScene scene, int seed) => (_scene, _random) = (scene, new Random(seed));

        public float Blink { get; private set; }
        /// <summary>his head and eyes from his work to the rider</summary>
        public float Glance { get; private set; }
        public float Sip { get; private set; }
        /// <summary>at the desk: his hands at the keys, his right hand at the mouse, and sat back to look at the mountain</summary>
        public float Typing { get; private set; } = 1;
        public float Mousing { get; private set; }
        public float Leaning { get; private set; }
        /// <summary>at the bench: where the tool is in its stroke along the board or its turn (-1..1), and how far it is lifted
        /// off</summary>
        public float Stroke { get; private set; } = -1;
        public float Lifted { get; private set; }

        /// <summary>0..1, how good the moment is, told from outside: the toast, or the talk at the bar</summary>
        public float Pleased { private get; set; }
        /// <summary>0..1, and his brows from drawn together over his work (-1) to up (1)</summary>
        public float Smile { get; private set; }
        public float Brows { get; private set; }

        /// <summary>a toast is on: he starts nothing of his own</summary>
        public bool Held { get; set; }
        /// <summary>neither drinking nor looking over</summary>
        public bool Free => Sip == 0 && (_look < 0 || Waits);
        /// <summary>a change he will look at once the toast is done: one he had begun on he finishes, or the toast would wait for
        /// ever</summary>
        bool Waits => Held && _look == 0;

        /// <summary>something changed on the rider: he looks over, or keeps looking; in a toast, once it is done</summary>
        public void Notice()
        {
            if (_look < 0) _look = 0;
            else if (_look > Notices + Turn) _look = Notices + Turn;
        }

        float Between(float least, float most) => least + (most - least) * (float)_random.NextDouble();

        public void Frame(float dt)
        {
            Eyes(dt);
            Glances(dt);
            if (_scene == LocalScene.Cheers) Drinks(dt);
            else if (_scene == LocalScene.Desk) Works(dt);
            else if (_scene >= LocalScene.Wax) Tunes(dt);
            Feels(dt);
        }

        /// <summary>a smile comes quicker than it goes</summary>
        void Feels(float dt)
        {
            bool working = _scene != LocalScene.Cheers;
            float smile = Math.Max(Pleased, 0.8f * Glance);
            Smile = Toward(Smile, smile, dt, smile > Smile ? SmileComes : SmileGoes);
            float brows = Math.Max(Math.Max(0.9f * Glance, 0.5f * Pleased), 0.5f * Leaning);
            Brows = Toward(Brows, brows > 0.1f ? brows : working ? -0.5f : 0, dt, SmileComes);
        }

        /// <summary>the blink alone: all he does beside breathing with Reduce motion</summary>
        public void Eyes(float dt)
        {
            _blinkIn -= dt;
            if (_blinkIn <= -BlinkTime) _blinkIn = _random.NextDouble() < 0.15 ? 0.12f : Between(BlinkLeast, BlinkMost);
            Blink = _blinkIn > 0 ? 0 : (float)Math.Sin(Math.PI * Math.Min(1, -_blinkIn / BlinkTime));
        }

        void Glances(float dt)
        {
            if (_look >= 0 && Sip == 0 && !Waits) _look += dt;
            float on = _look - Notices, off = on - Turn - Looks;
            Glance = _look < 0 || on <= 0 ? 0 : Ease(off > 0 ? 1 - off / Back : on / Turn);
            if (off >= Back) _look = -1;
        }

        void Drinks(float dt)
        {
            bool waits = _sipIn > 0 && (_look >= 0 || Held);
            _sipIn = waits ? Math.Max(_sipIn - dt, 1e-3f) : _sipIn - dt;
            float t = -_sipIn;
            Sip = t <= 0 ? 0 : Ease(t < Raise ? t / Raise : t < Raise + Drink ? 1 : 1 - (t - Raise - Drink) / Lower);
            if (t >= Raise + Drink + Lower) _sipIn = Between(SipLeast, SipMost);
        }

        void Works(float dt)
        {
            _jobLeft -= dt;
            if (_jobLeft <= 0)
            {
                _job = (Job)(((int)_job + 1 + _random.Next(2)) % 3);
                _jobLeft = _job == Job.Type ? Between(4, 9) : _job == Job.Mouse ? Between(2.5f, 5) : Between(3.5f, 6);
            }
            bool away = _look >= Notices; // his hands stop while he looks over
            Typing = Toward(Typing, _job == Job.Type && !away ? 1 : 0, dt, Shift);
            Mousing = Toward(Mousing, _job == Job.Mouse && !away ? 1 : 0, dt, Shift);
            Leaning = Toward(Leaning, _job == Job.Think ? 1 : 0, dt, 2.2f * Shift);
        }

        void Tunes(float dt)
        {
            float stroke = _scene == LocalScene.Wax ? WaxTime : TurnTime, round = Strokes * stroke + Checks;
            if (_look < Notices) _work = (_work + dt) % round; // he stops where he is to look up
            float at = Math.Min(_work, Strokes * stroke);
            Stroke = -(float)Math.Cos(2 * Math.PI * at / stroke);
            Lifted = Toward(Lifted, _work > Strokes * stroke || _look >= Notices ? 1 : 0, dt, LiftShift);
        }

        /// <summary>eased to `to`, all but there in three times `lag` (s)</summary>
        static float Toward(float x, float to, float dt, float lag) => to + (x - to) * (float)Math.Exp(-dt / lag);

        static float Ease(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }
    }
}
