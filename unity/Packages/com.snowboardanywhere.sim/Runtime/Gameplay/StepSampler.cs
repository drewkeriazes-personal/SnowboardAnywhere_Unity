namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Counts the sim's fixed steps (one call per <see cref="Rider.OnStep"/>) and marks every <see cref="Every"/>th as a
    /// sample, so a recorder samples at the same rate at any frame rate. A frame timer that resets to zero on each sample
    /// drops the remainder and samples late by up to a frame (TS's TimeTrial, Replay and Outrun crumbs).
    /// </summary>
    public sealed class StepSampler
    {
        int steps;

        public StepSampler(int every) { Every = every; }

        /// <summary>fixed steps between samples</summary>
        public int Every { get; }

        /// <summary>Count from zero again: the next sample is <see cref="Every"/> steps on, or the next step when <paramref name="sampleNext"/>.</summary>
        public void Restart(bool sampleNext = false) => steps = sampleNext ? Every - 1 : 0;

        /// <summary>Count one step; true when it is a sample.</summary>
        public bool Step() => ++steps % Every == 0;
    }
}
