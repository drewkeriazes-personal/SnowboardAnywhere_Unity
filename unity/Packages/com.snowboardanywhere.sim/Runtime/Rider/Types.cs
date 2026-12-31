using System;

namespace SnowboardAnywhere.Sim
{
    // The rider's input and state types. Port of game/src/sim/rider/types.ts.

    public sealed class Input
    {
        /// <summary>-1 left .. +1 right</summary>
        public double Steer;
        public bool Tuck, Brake, JumpHeld, JumpReleased, Grab;
        /// <summary>
        /// How far the tuck and the brake are pressed, 0..1, read only while <see cref="Tuck"/> or <see cref="Brake"/> is
        /// held: trigger travel on a pad, 1 for a key. They scale the tuck's drag and the brake's swing; everything else
        /// the two inputs do is all or nothing.
        /// </summary>
        public double TuckDepth = 1, BrakeDepth = 1;
        /// <summary>
        /// how far the board is asked across a rail or box, its nose to the left or the right of his travel, 0..1
        /// (<see cref="RailAim"/>): L2 and R2, which tuck and brake everywhere else
        /// </summary>
        public double AcrossLeft, AcrossRight;
        /// <summary>the same two from the first touch, 0..1: what the board does on the snow (<see cref="Swing"/>)</summary>
        public double SwingLeft, SwingRight;
        /// <summary>a key asks for it, so it has no depth: how long it is held stands in on the snow (<see cref="Swing"/>)</summary>
        public bool AcrossKey;
        /// <summary>
        /// the stick's fore-aft, -1 back .. +1 forward, read with <see cref="Rider.SnowTriggers"/> on, where forward is
        /// the way down the hill (<see cref="Downhill"/>) and not a tuck
        /// </summary>
        public double Fore;
        /// <summary>
        /// how far the player pushes forward, 0..1, however his controls say it: the stick, the tuck's button or both triggers;
        /// 0 with the brake or the jump (<see cref="Skater"/>)
        /// </summary>
        public double Ahead;
        /// <summary>the tuck's own button held whatever it does on the snow, for a lift's fast-forward</summary>
        public bool TuckButton;
        /// <summary>Left Ctrl held: deep squat (FEAT-111)</summary>
        public bool Squat;
        /// <summary>hold to skate on the flat with the back foot out (FEAT-085)</summary>
        public bool Skate;
        /// <summary>FEAT-112: -1 lean back (nose up, ollie) .. +1 lean forward (tail up, nollie)</summary>
        public double Lean;
        /// <summary>FEAT-140: weight forward (+1) or back (-1) to balance a press or a loaded ollie</summary>
        public double Balance;
        /// <summary>
        /// the press buttons alone (Q / R1 nose +1, Z / L1 tail -1, 0 neither or both): <see cref="Lean"/> without the
        /// jump's W / S, so one pressed while jump is held cancels the jump into a press (<see cref="JumpHold"/>)
        /// </summary>
        public double PressButton;

        /// <summary>a copy of all of `from`, for a step that rides with some of it changed</summary>
        internal void Set(Input from)
        {
            Steer = from.Steer; Tuck = from.Tuck; Brake = from.Brake; JumpHeld = from.JumpHeld; JumpReleased = from.JumpReleased;
            Grab = from.Grab; TuckDepth = from.TuckDepth; BrakeDepth = from.BrakeDepth; Squat = from.Squat; Skate = from.Skate;
            AcrossLeft = from.AcrossLeft; AcrossRight = from.AcrossRight; SwingLeft = from.SwingLeft; SwingRight = from.SwingRight;
            AcrossKey = from.AcrossKey; Fore = from.Fore; Ahead = from.Ahead;
            TuckButton = from.TuckButton; Lean = from.Lean; Balance = from.Balance; PressButton = from.PressButton;
        }
    }

    public sealed class SurfaceInfo
    {
        public double Rock, Scree, Groomed, Canopy;
        /// <summary>how closed and tall the canopy is overhead, 0..1 (the pack's 10 m canopy grid; 0 without one)</summary>
        public double Stand;
        /// <summary>FEAT-059: mogul amplitude under the rider, metres (0 off the bump fields)</summary>
        public double Moguls;
        /// <summary>0..1 how bumped up a groomed run is under the rider by this hour (<see cref="AfternoonBumps"/>)</summary>
        public double Soft;
        /// <summary>FEAT-159: 0..1 brush the board is riding through</summary>
        public double Shrub;
        /// <summary>FEAT-333: 0..1 how worn the snow is by a tree line (packed, tracked)</summary>
        public double Worn;
    }

    public enum Discipline { Board, Ski }
    /// <summary>FEAT-140: how a held press ends: let go (or left the snow), dropped flat, slammed or stalled</summary>
    public enum PressEnd { Clean, Flat, Slam, Stall }
    /// <summary>
    /// A held press that ended: how, which end (+1 nose, -1 tail), how long (s) and how far (m) it was held, whether it
    /// was ridden switch, and the trick it was landed into from ("" for none).
    /// </summary>
    public readonly struct PressEnded
    {
        public readonly PressEnd How;
        public readonly double Dir, Time, Distance;
        public readonly bool Switch;
        public readonly string From;

        public PressEnded(PressEnd how, double dir, double time, double distance, bool @switch, string from)
        {
            How = how; Dir = dir; Time = time; Distance = distance; Switch = @switch; From = from;
        }
    }

    /// <summary>
    /// A turn that ended: on-snow riding between two edge sign changes. Its on-snow time (s), the share of that time the
    /// board was not skidding (0..1), the peak edge angle (degrees), the mean speed (m/s), whether it ended riding switch,
    /// the mean powder share under the board (0..1) and the biggest mogul amplitude under it (m).
    /// </summary>
    public readonly struct TurnEnded
    {
        public readonly double Time, Carve, EdgePeak, Speed;
        public readonly bool Switch;
        public readonly double Powder, Moguls;

        public TurnEnded(double time, double carve, double edgePeak, double speed, bool @switch, double powder, double moguls)
        {
            Time = time; Carve = carve; EdgePeak = edgePeak; Speed = speed; Switch = @switch; Powder = powder; Moguls = moguls;
        }
    }

    /// <summary>How a landing went: clean, a wobble, or a slam that crashed</summary>
    public enum LandingQuality { Clean, Sketchy, Crash }

    /// <summary>
    /// A touchdown from the air: the air time (s), the spin and flip turned through (degrees, unsigned), whether grab was
    /// held as the board touched down, and how it went.
    /// </summary>
    public readonly struct Landing
    {
        public readonly double Air, Spin, Flip;
        /// <summary>the speed into the snow as it was judged (m/s), and the board off its travel, 0 to 90 (degrees)</summary>
        public readonly double Impact, Off;
        public readonly bool Grab;
        public readonly LandingQuality Quality;
        /// <summary>what was wrong with it</summary>
        public readonly LandingFault Fault;

        public Landing(double air, double spin, double flip, bool grab, LandingQuality quality, double impact, double off,
            LandingFault fault = LandingFault.None)
        {
            Air = air; Spin = spin; Flip = flip; Grab = grab; Quality = quality; Impact = impact; Off = off; Fault = fault;
        }
    }

    /// <summary>Why the rider went down: a slam or hit, a carve washing out, an edge catch, a rail hit square, or a fall off one</summary>
    public enum FallReason { Crash, Washout, Catch, Rail, TipOff }

    /// <summary>
    /// FEAT-555: a grind along the line (50-50) or with the board across it (boardslide), and the same two with the weight
    /// held on one end
    /// </summary>
    public enum GrindStyle { FiftyFifty, Boardslide, NosePress, TailPress, Noseslide, Tailslide }
    /// <summary>how a grind ended: off the end, tipped off a side (or stalled), or popped</summary>
    public enum GrindExit { End, Side, Pop }

    /// <summary>
    /// A grind that ended: its style, how it ended, whether it was ridden switch, the metres and seconds on the jib, the
    /// spin it was entered with ("" for none), whether it was a rail or a box, and how far the board was turned on it (degrees: whole
    /// half turns, or the odd quarter where he left it across)
    /// </summary>
    public readonly struct GrindEnded
    {
        public readonly GrindStyle Style;
        public readonly GrindExit How;
        public readonly bool Switch;
        public readonly double Distance, Time;
        public readonly string From;
        public readonly JibType Jib;
        public readonly int Turned;

        public GrindEnded(GrindStyle style, GrindExit how, bool @switch, double distance, double time, string from, JibType jib,
            int turned = 0)
        {
            Style = style; How = how; Switch = @switch; Distance = distance; Time = time; From = from; Jib = jib;
            Turned = turned;
        }
    }

    /// <summary>FEAT-140: Settings > Game > Press balance</summary>
    public enum PressMode { On, Easy, Hard, Off }
    /// <summary>FEAT-311 / BUG-055: Real (lifelike) or Arcade (big air) pops</summary>
    public enum JumpMode { Arcade, Real }
    /// <summary>BUG-054: the back foot out to skate and back in</summary>
    public enum SkateState { None, Unclip, On, Clip }
    /// <summary>FEAT-067: binding transition in progress</summary>
    public enum StrapState { None, Off, On }

    /// <summary>
    /// The rider enums as TS writes them ("board", "on", "arcade"): the settings, save files and golden traces carry
    /// this text, so the C# member names can change without touching the wire. TS names are the C# names with a
    /// lowercase first letter.
    /// </summary>
    public static class WireText
    {
        public static string Of<T>(T value) where T : struct, Enum
        {
            string name = value.ToString();
            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        public static T Parse<T>(string text) where T : struct, Enum => (T)Enum.Parse(typeof(T), text, true);

        /// <summary>a member's wire name, any case; false for anything else, a number in any spelling (" 1", "+1") included</summary>
        public static bool TryParse<T>(string text, out T value) where T : struct, Enum =>
            Enum.TryParse(text, true, out value) && char.IsLetter(text.Trim()[0]) && Enum.IsDefined(typeof(T), value);

        /// <summary>a saved setting's value, or <paramref name="fallback"/> for one this build doesn't know (a hand edit, another version)</summary>
        public static T ParseOr<T>(string text, T fallback) where T : struct, Enum => TryParse(text, out T value) ? value : fallback;
    }

    public static class RiderMath
    {
        /// <summary>wrap an angle to -PI..PI</summary>
        public static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));
    }
}
