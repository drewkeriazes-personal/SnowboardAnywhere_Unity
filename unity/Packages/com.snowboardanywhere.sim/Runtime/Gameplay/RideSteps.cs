using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The ride's one clock: real frame time cut into fixed 1/120 s steps, so the lift, the rider and what chases him end
    /// in the same place at any frame rate. Each step runs the lift, then the rider unless it carries him, then
    /// <see cref="Stepped"/>. The time left over is <see cref="Alpha"/>, for views to blend between the last two steps.
    /// </summary>
    public sealed class RideSteps
    {
        /// <summary>the most a frame catches up, s: a longer hitch drops time instead of fast-forwarding the ride</summary>
        public const double CatchUp = 0.1;

        readonly Rider _rider;
        double _left;
        bool _pressed, _halted;

        public RideSteps(Rider rider) => _rider = rider;

        /// <summary>the lift ride, or null with no lifts</summary>
        public LiftRide Lift { get; set; }
        /// <summary>the last step carried the rider on a lift</summary>
        public bool OnLift { get; private set; }
        /// <summary>the lift passed a tower on one of this frame's steps</summary>
        public bool TowerPassed { get; private set; }
        /// <summary>how far this frame is past its last step, as a share of a step</summary>
        public double Alpha => _left / Tuning.Step;
        /// <summary>
        /// ahead of each step that takes the frame's input, with how far through the frame's real time it ends (0..1, 1 on the
        /// last): who reads the hands brings that input up to it here
        /// </summary>
        public Action<double> Reading { get; set; }
        /// <summary>keeps every step's input, or null</summary>
        public RunLog Log { get; set; }
        /// <summary>after each step, the rider moved (or standing): what runs beside him takes its step here</summary>
        public event Action Stepped;

        /// <summary>
        /// A frame of <paramref name="dt"/> s riding. <paramref name="interact"/> (board, or skip to the top) counts once,
        /// on the next step: above 120 fps a frame can have none.
        /// </summary>
        public void Ride(double dt, Input input, bool interact)
        {
            _pressed |= interact;
            Run(dt, input, true);
        }

        /// <summary>a frame behind the map: a lift carries on, a rider off it stands</summary>
        public void Carry(double dt)
        {
            _pressed = false;
            Run(dt, null, true);
        }

        /// <summary>a frame the rider is held, a lift ride too (the free camera, the eat); what runs beside him goes on</summary>
        public void Hold(double dt)
        {
            _pressed = false;
            Run(dt, null, false);
        }

        /// <summary>called on a step (a catch): the rider takes no more of this frame's steps</summary>
        public void Halt() => _halted = true;

        /// <summary>not on a lift until the next frame says so (a replay on the rider)</summary>
        public void OffLift() => OnLift = false;

        /// <summary>the rider put down somewhere: off any lift, the clock at a step</summary>
        public void Clear()
        {
            Lift?.cancel();
            OnLift = false;
            _pressed = false;
            _left = 0;
        }

        /// <summary><paramref name="input"/> null: the rider takes no steps of his own</summary>
        void Run(double dt, Input input, bool lifts)
        {
            if (dt > 0) _left += Math.Min(dt, CatchUp);
            TowerPassed = false;
            _halted = false;
            OnLift = lifts && Lift != null && Lift.riding;
            for (int done = 1; _left >= Tuning.Step; done++)
            {
                _left -= Tuning.Step;
                if (input != null) Reading?.Invoke(_left < Tuning.Step ? 1 : done / (done + Math.Floor(_left / Tuning.Step + 1e-6)));
                OnLift = lifts && !_halted && LiftStep(input);
                if (!OnLift)
                {
                    if (input != null && !_halted) RiderStep(input);
                    else _rider.KeepPose();
                }
                Stepped?.Invoke();
            }
            _rider.Alpha = Alpha;
        }

        /// <summary>his own step, on the input as the log keeps it when there is one</summary>
        void RiderStep(Input input)
        {
            if (Log == null) { _rider.Update(Tuning.Step, input); return; }
            var kept = Log.Step(input);
            _rider.Update(Tuning.Step, kept);
            input.JumpReleased = kept.JumpReleased; // the step takes the release, as from the input itself
            Log.Stepped();
        }

        /// <summary>true when the lift carries the rider this step</summary>
        bool LiftStep(Input input)
        {
            if (Lift == null) return false;
            bool was = Lift.riding, pressed = _pressed;
            _pressed = false;
            bool on = Lift.update(_rider, Tuning.Step, pressed, input != null && (input.Tuck || input.TuckButton));
            TowerPassed |= was && on && Lift.passedTower;
            return on;
        }
    }
}
