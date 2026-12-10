namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Evenly spaced samples off the sim's fixed 1/120 s step (call <see cref="Step"/> from Rider.OnStep): every
    /// <c>every</c>-th step since the last <see cref="Restart"/> is a sample, so the spacing is the same at any frame rate.
    /// A timer fed frame times can only fire on a frame and drifts with the frame rate: TS's ghost, replay and Outrun crumb
    /// timers zero their accumulator on each sample, so at 60 fps a 0.25 s crumb takes 16 frames (0.267 s).
    /// </summary>
    public sealed class StepSampler
    {
        readonly int _every;
        int _steps;

        public StepSampler(int every) { _every = every; }

        /// <summary>samples taken since the last Restart</summary>
        public int Samples => _steps / _every;

        /// <summary>Count one fixed step; true when it is a sample.</summary>
        public bool Step() => ++_steps % _every == 0;

        /// <summary>Start counting again: the next sample is a full spacing away.</summary>
        public void Restart() => _steps = 0;

        /// <summary>Start counting again with the next step a sample, as a TS timer that starts full does.</summary>
        public void RestartOnNextStep() => _steps = _every - 1;
    }
}
