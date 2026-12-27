using System;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// What the rider says: now and then, quietly, and never the same take twice running. A slot with no recording is silent.
    /// Runs on the main thread.
    /// </summary>
    public sealed class RiderVoice
    {
        /// <summary>s: the least time from the start of one word to the next, whatever happens</summary>
        public const double Gap = 8;
        /// <summary>the level of a take at full peak: under the board, over the wind</summary>
        const double Quiet = 0.16;
        /// <summary>the shock of a landing that gets a small grunt, and a big one</summary>
        const double Hard = 0.35, Heavy = 0.6;
        /// <summary>a fall that is one, as RideAudio hears it; a replayed one (0.5) and a brush with a tree are not</summary>
        const double Falls = 1.15;
        /// <summary>how near to going over he is when he says so, and where he has it back</summary>
        const double Nearly = 0.75, Safe = 0.3;
        /// <summary>s of air worth laughing about</summary>
        const double BigAir = 1.6;
        /// <summary>how out of breath he is before he pants, on foot</summary>
        const double Winded = 0.7;
        /// <summary>m/s: standing still, catching his breath after WorkFor s of hard riding</summary>
        const double Still = 0.5, WorkFor = 25;

        readonly SoundTakes _takes;
        readonly Rng _random;
        readonly Action<Voice> _play;
        readonly TakePicker[] _pickers = Enum.GetValues(typeof(VoiceSlot)).Cast<VoiceSlot>().Select(_ => new TakePicker(true)).ToArray();
        Voice _speaking;
        double _since = Gap, _work, _wait;
        VoiceSlot? _next;
        bool _fallen, _nearly, _on = true;

        public RiderVoice(SoundTakes takes, Rng random, Action<Voice> play)
        {
            _takes = takes;
            _random = random;
            _play = play;
        }

        /// <summary>Settings > Audio > Rider voice; off stops him mid-word</summary>
        public bool On
        {
            get => _on;
            set
            {
                _on = value;
                if (value) return;
                Forget();
                _speaking?.Cut();
            }
        }

        public void Step(IRideSounds r, double dt)
        {
            _since += dt;
            if (_next is VoiceSlot due && (_wait -= dt) <= 0)
            {
                _next = null;
                Say(due);
            }
            bool fallen = r.crashed > Falls;
            if (fallen && !_fallen) Maybe(VoiceSlot.Oof, 0.6, 0.1);
            _fallen = fallen;

            if (r.tipping > Nearly && !_nearly)
            {
                _nearly = true;
                Maybe(VoiceSlot.Whoa, 0.35, 0.05);
            }
            else if (r.tipping < Safe) _nearly = false;

            if (r.onFoot)
            {
                if (r.exertion > Winded) Maybe(VoiceSlot.HardBreathing, 0.25 * dt, 0);
                return;
            }
            if (r.onLift) _work = 0;
            else if (r.speed > Still) _work += SnowShares.Unit(Math.Abs(r.lateralG)) * dt;
            else if (_work > WorkFor)
            {
                _work = 0;
                Maybe(VoiceSlot.Breath, 0.7, 0.6);
            }
        }

        /// <summary>a landing ridden away from: <paramref name="shock"/> 0..1 after <paramref name="air"/> s</summary>
        public void Landed(double shock, double air)
        {
            if (shock >= Heavy) Maybe(VoiceSlot.GruntBig, 0.5, 0.03);
            else if (shock >= Hard) Maybe(VoiceSlot.GruntSmall, 0.3, 0.03);
            else if (air >= BigAir) Maybe(VoiceSlot.Laugh, 0.2, 0.9);
        }

        /// <summary>at <paramref name="chance"/>, say it <paramref name="after"/> s from now; a fall talks over what was waiting</summary>
        void Maybe(VoiceSlot slot, double chance, double after)
        {
            if (!_on || _since < Gap || _next != null && slot != VoiceSlot.Oof || _takes.Of(slot).Length == 0) return;
            if (_random.next() >= chance) return;
            _next = slot;
            _wait = after;
        }

        void Say(VoiceSlot slot)
        {
            var takes = _takes.Of(slot);
            int i = _pickers[(int)slot].Next(takes.Length, _random.next());
            if (i < 0) return;
            _since = 0;
            double level = Quiet * Math.Pow(10, (_random.next() * 3 - 1.5) / 20), pitch = 0.97 + 0.06 * _random.next();
            _play(_speaking = Voice.Of(takes[i], level, pitch, 9000));
        }

        /// <summary>the moment is gone (a restart, a menu): what he was about to say goes with it</summary>
        public void Forget()
        {
            _next = null;
            _work = 0;
            _nearly = false;
        }
    }
}
