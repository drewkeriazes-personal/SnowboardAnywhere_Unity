using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A ride on the game's own clock with its inputs and its samples kept, and the same ride again from the inputs.</summary>
    sealed class TapedRide
    {
        /// <summary>what frames last (s): 60, 144 and 30 fps, one too short for a step, a hitch</summary>
        static readonly double[] Frames = { 1.0 / 60, 1.0 / 144, 1.0 / 30, 0.004, 1.0 / 60, 0.09 };

        public readonly Rider R;
        public readonly RideSteps Clock;
        public readonly RunLog Log;
        public readonly Replay Path = new Replay();
        public readonly List<string> Tricks = new List<string>();
        public readonly List<FallReason> Falls = new List<FallReason>();
        readonly Input _input = new Input();
        int _frame;

        public TapedRide(Rider r)
        {
            R = r;
            Log = new RunLog(r);
            Clock = new RideSteps(r) { Log = Log };
            r.OnStep += () => Path.step(r, false);
            r.TrickLanded += Tricks.Add;
            r.Fell += Falls.Add;
        }

        /// <summary>`seconds` of frames of uneven length, `hands` setting the input for each step</summary>
        public TapedRide Ride(double seconds, Action<Input, Rider> hands = null, Action<Rider> eachFrame = null)
        {
            Clock.Reading = _ => hands?.Invoke(_input, R);
            for (double t = 0; t < seconds;)
            {
                double dt = Frames[_frame++ % Frames.Length];
                eachFrame?.Invoke(R);
                Clock.Ride(dt, _input, false);
                t += dt;
            }
            return this;
        }

        /// <summary>the log as a file gives it back</summary>
        public RunRecording Saved() => RunRecording.Read(Log.Cut(0, Log.T).ToText());

        /// <summary>all of it ridden again by `fresh`, against the recorded samples</summary>
        public ResimResult Again(Rider fresh, Action<Rider> before = null) => Resim.Run(Saved(), fresh, Path.samples, before);
    }
}
