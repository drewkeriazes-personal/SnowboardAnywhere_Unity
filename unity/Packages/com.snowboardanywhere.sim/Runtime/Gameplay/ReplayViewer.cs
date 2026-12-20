using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The replay viewer's cameras, in the order C cycles them.</summary>
    public enum ReplayCamera { Follow, Trackside, Free }

    /// <summary>One frame of the replay viewer's keys (keyboard or pad), each true on the frame it went down.</summary>
    public struct ReplayKeys
    {
        public bool PlayPause, Faster, Slower, NextCamera, Clean, Photo, ZoomOut, ZoomIn, Earlier, Later;
        /// <summary>-debug only: I and O mark the take's in and out, L saves it</summary>
        public bool MarkIn, MarkOut, SaveTake;
        /// <summary>-1, 0 or 1 while a scrub key is held</summary>
        public int Scrub;
    }

    /// <summary>What a viewer frame changed that the app acts on.</summary>
    [Flags]
    public enum ReplayChange { None = 0, Camera = 1, Hour = 2, Photo = 4, SaveTake = 8 }

    /// <summary>
    /// The replay viewer's clock and keys over a <see cref="Replay"/>: play and pause, the speed, the scrub, the camera,
    /// the clean view, the photo zoom and the hour. The app draws and places; this only keeps the state.
    /// Port of game/src/states/ReplayState.ts.
    /// </summary>
    public sealed class ReplayViewer
    {
        public static readonly double[] Speeds = { 0.25, 0.5, 1, 2 };
        /// <summary>the viewer opens this many seconds before the end</summary>
        public const double OpensBefore = 30;
        /// <summary>scrub rate (recording seconds per second)</summary>
        public const double ScrubRate = 5;
        /// <summary>the photo zoom's step and limit (deg added to the field of view)</summary>
        public const double ZoomStep = 5, ZoomLimit = 35;
        /// <summary>the hour's step and range</summary>
        public const double HourStep = 0.5, FirstHour = 6, LastHour = 20;
        /// <summary>the hour when the Time of day setting is not an hour</summary>
        public const double DefaultHour = 12;
        /// <summary>samples (20 Hz) recorded before the viewer opens: about a second of riding</summary>
        public const int MinSamples = 20;
        /// <summary>the shortest take L saves (s)</summary>
        public const double MinTake = 1;

        /// <summary>recording time shown (s)</summary>
        public double Time { get; private set; }
        public bool Playing { get; private set; }
        public double Speed { get; private set; } = 1;
        public ReplayCamera Camera { get; private set; }
        /// <summary>H: the HUD and the bar hidden for a clean view</summary>
        public bool Clean { get; private set; }
        /// <summary>- / =: degrees added to the field of view</summary>
        public double PhotoFov { get; private set; }
        public double Hour { get; private set; } = DefaultHour;
        /// <summary>
        /// the take's marks, recording time (null: not set). Kept while the viewer is closed and opened again in the
        /// session, as TS keeps them on its one ReplayState
        /// </summary>
        public double? TakeIn { get; private set; }
        public double? TakeOut { get; private set; }

        /// <summary>
        /// the marked span, or null when a mark is missing or the out is less than <see cref="MinTake"/> after the in (an out
        /// before the in included: it is refused, not swapped, as TS's check refuses it before its swap)
        /// </summary>
        public (double From, double To)? TakeSpan =>
            TakeIn is double a && TakeOut is double b && b - a >= MinTake ? (a, b) : ((double, double)?)null;

        /// <summary>
        /// Why the viewer can't open now, or null when it can (K and the pause menu's Replay both ask), in TS's order.
        /// </summary>
        public static string Blocked(bool outrunOn, bool onLift, bool unstrapped, int samples) =>
            outrunOn ? "not during Outrun"
            : onLift ? "not on a lift"
            : unstrapped ? "strap in first"
            : samples <= MinSamples ? "ride a little first"
            : null;

        /// <summary>opened: 30 s before the end, playing at 1x on the follow camera, at the setting's hour (null: not an hour)</summary>
        public void Open(Replay replay, double? settingHour)
        {
            Time = Math.Max(replay.start, replay.end - OpensBefore);
            Playing = true;
            Speed = 1;
            Camera = ReplayCamera.Follow;
            PhotoFov = 0;
            Hour = settingHour ?? DefaultHour;
        }

        /// <summary>closed: the clean view off (the next open keeps the rest, as it resets them)</summary>
        public void Close() => Clean = false;

        /// <summary>one frame of dt s with these keys; the time stays inside the recording</summary>
        public ReplayChange Frame(Replay replay, double dt, in ReplayKeys k)
        {
            var change = ReplayChange.None;
            double start = replay.start, end = replay.end;
            if (k.PlayPause)
            {
                if (Time >= end - 0.01) Time = start;
                Playing = !Playing;
            }
            // both speed keys in one frame: Slower wins, each from the speed before the frame
            int si = Array.IndexOf(Speeds, Speed);
            if (k.Faster) Speed = Speeds[Math.Min(Speeds.Length - 1, si + 1)];
            if (k.Slower) Speed = Speeds[Math.Max(0, si - 1)];
            if (k.Scrub != 0) Time += k.Scrub * ScrubRate * dt;
            else if (Playing) Time += dt * Speed;
            if (Time >= end) { Time = end; Playing = false; }
            if (Time < start) Time = start;
            if (k.NextCamera)
            {
                Camera = (ReplayCamera)(((int)Camera + 1) % 3);
                change |= ReplayChange.Camera;
            }
            if (k.Clean) Clean = !Clean;
            if (k.Photo) change |= ReplayChange.Photo;
            // after the clock moves, as TS reads the keys after its time step
            if (k.MarkIn) TakeIn = Time;
            if (k.MarkOut) TakeOut = Time;
            if (k.SaveTake) change |= ReplayChange.SaveTake;
            if (k.ZoomOut) PhotoFov = Math.Max(-ZoomLimit, PhotoFov - ZoomStep);
            if (k.ZoomIn) PhotoFov = Math.Min(ZoomLimit, PhotoFov + ZoomStep);
            if (k.Earlier || k.Later)
            {
                Hour = Math.Max(FirstHour, Math.Min(LastHour, Hour + (k.Later ? HourStep : -HourStep)));
                change |= ReplayChange.Hour;
            }
            return change;
        }
    }
}
