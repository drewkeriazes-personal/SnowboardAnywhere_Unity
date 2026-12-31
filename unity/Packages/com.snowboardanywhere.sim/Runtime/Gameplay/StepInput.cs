using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What the rider was told on one 1/120 s step, in 24 bytes. The ride steps with <see cref="To"/>'s input, not the one
    /// it was made of, so what is kept is exactly what he rode. 16 bits a number: 8 would round a slack trigger's tuck away.
    /// </summary>
    public readonly struct StepInput
    {
        /// <summary>the numbers a step holds</summary>
        public const int Numbers = 11;
        const double Full = short.MaxValue;

        [Flags]
        enum Held : ushort
        {
            None = 0, Tuck = 1, Brake = 2, Jump = 4, JumpReleased = 8, Grab = 16, AcrossKey = 32, TuckButton = 64, Squat = 128, Skate = 256,
            Boost = 512, Nose = 1024, Tail = 2048,
        }

        readonly short _steer, _lean, _balance, _fore, _ahead, _tuck, _brake, _acrossLeft, _acrossRight, _swingLeft, _swingRight;
        readonly Held _held;

        /// <summary>this step's `input`, and whether Outrun's boost pushes him</summary>
        public StepInput(Input input, bool boost)
        {
            _steer = Round(input.Steer); _lean = Round(input.Lean); _balance = Round(input.Balance);
            _fore = Round(input.Fore); _ahead = Round(input.Ahead); _tuck = Round(input.TuckDepth); _brake = Round(input.BrakeDepth);
            _acrossLeft = Round(input.AcrossLeft); _acrossRight = Round(input.AcrossRight);
            _swingLeft = Round(input.SwingLeft); _swingRight = Round(input.SwingRight);
            _held = (input.Tuck ? Held.Tuck : 0) | (input.Brake ? Held.Brake : 0) | (input.JumpHeld ? Held.Jump : 0)
                | (input.JumpReleased ? Held.JumpReleased : 0) | (input.Grab ? Held.Grab : 0) | (input.AcrossKey ? Held.AcrossKey : 0)
                | (input.TuckButton ? Held.TuckButton : 0) | (input.Squat ? Held.Squat : 0) | (input.Skate ? Held.Skate : 0)
                | (boost ? Held.Boost : 0) | (input.PressButton > 0 ? Held.Nose : 0) | (input.PressButton < 0 ? Held.Tail : 0);
        }

        /// <summary>a step read back, from what <see cref="Number"/> and <see cref="Buttons"/> gave</summary>
        internal StepInput(short[] n, ushort buttons)
        {
            _steer = n[0]; _lean = n[1]; _balance = n[2]; _fore = n[3]; _ahead = n[4]; _tuck = n[5]; _brake = n[6];
            _acrossLeft = n[7]; _acrossRight = n[8]; _swingLeft = n[9]; _swingRight = n[10];
            _held = (Held)buttons;
        }

        internal ushort Buttons => (ushort)_held;

        internal short Number(int i)
        {
            switch (i)
            {
                case 0: return _steer;
                case 1: return _lean;
                case 2: return _balance;
                case 3: return _fore;
                case 4: return _ahead;
                case 5: return _tuck;
                case 6: return _brake;
                case 7: return _acrossLeft;
                case 8: return _acrossRight;
                case 9: return _swingLeft;
                case 10: return _swingRight;
                default: throw new ArgumentOutOfRangeException(nameof(i));
            }
        }

        static short Round(double v) => double.IsNaN(v) ? (short)0 : (short)Math.Round(Math.Max(-1, Math.Min(1, v)) * Full);

        bool Has(Held h) => (_held & h) != 0;

        public bool Boost => Has(Held.Boost);

        /// <summary>all of `input` set to this step</summary>
        public void To(Input input)
        {
            input.Steer = _steer / Full; input.Lean = _lean / Full; input.Balance = _balance / Full;
            input.Fore = _fore / Full; input.Ahead = _ahead / Full; input.TuckDepth = _tuck / Full; input.BrakeDepth = _brake / Full;
            input.AcrossLeft = _acrossLeft / Full; input.AcrossRight = _acrossRight / Full;
            input.SwingLeft = _swingLeft / Full; input.SwingRight = _swingRight / Full;
            input.Tuck = Has(Held.Tuck); input.Brake = Has(Held.Brake); input.JumpHeld = Has(Held.Jump);
            input.JumpReleased = Has(Held.JumpReleased); input.Grab = Has(Held.Grab); input.AcrossKey = Has(Held.AcrossKey);
            input.TuckButton = Has(Held.TuckButton); input.Squat = Has(Held.Squat); input.Skate = Has(Held.Skate);
            input.PressButton = Has(Held.Nose) ? 1 : Has(Held.Tail) ? -1 : 0;
        }
    }
}
