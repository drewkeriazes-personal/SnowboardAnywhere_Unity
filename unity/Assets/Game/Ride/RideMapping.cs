using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>One frame of the Ride actions' values (Ride.inputactions): each button's travel 0..1, the left stick's axes.</summary>
    public struct RideSnapshot
    {
        public float Left, Right, Tuck, Brake, Jump, Grab, Squat, PressNose, PressTail, Skate, AcrossLeft, AcrossRight;
        /// <summary>a key, which has no travel, holds AcrossLeft or AcrossRight</summary>
        public bool AcrossKey;
        /// <summary>the left stick as the pad sends it, y up: the only dead zone is the mapping's</summary>
        public float StickX, StickY;

        /// <summary>each button's furthest travel in the two; the sticks are left at rest</summary>
        internal static RideSnapshot Most(in RideSnapshot a, in RideSnapshot b) => new RideSnapshot
        {
            Left = Math.Max(a.Left, b.Left), Right = Math.Max(a.Right, b.Right), Tuck = Math.Max(a.Tuck, b.Tuck),
            Brake = Math.Max(a.Brake, b.Brake), Jump = Math.Max(a.Jump, b.Jump), Grab = Math.Max(a.Grab, b.Grab),
            Squat = Math.Max(a.Squat, b.Squat), PressNose = Math.Max(a.PressNose, b.PressNose),
            PressTail = Math.Max(a.PressTail, b.PressTail), Skate = Math.Max(a.Skate, b.Skate),
            AcrossLeft = Math.Max(a.AcrossLeft, b.AcrossLeft), AcrossRight = Math.Max(a.AcrossRight, b.AcrossRight),
            AcrossKey = a.AcrossKey || b.AcrossKey,
        };

        /// <summary>`now`, with each button that was up in `before` and is up again, but went past `press` between, down</summary>
        internal static RideSnapshot Tapped(in RideSnapshot before, in RideSnapshot peak, in RideSnapshot now, float press)
        {
            float Of(float was, float most, float to) => was <= press && to <= press && most > press ? most : to;
            var s = now;
            s.Left = Of(before.Left, peak.Left, now.Left); s.Right = Of(before.Right, peak.Right, now.Right);
            s.Tuck = Of(before.Tuck, peak.Tuck, now.Tuck); s.Brake = Of(before.Brake, peak.Brake, now.Brake);
            s.Jump = Of(before.Jump, peak.Jump, now.Jump); s.Grab = Of(before.Grab, peak.Grab, now.Grab);
            s.Squat = Of(before.Squat, peak.Squat, now.Squat); s.Skate = Of(before.Skate, peak.Skate, now.Skate);
            s.PressNose = Of(before.PressNose, peak.PressNose, now.PressNose);
            s.PressTail = Of(before.PressTail, peak.PressTail, now.PressTail);
            s.AcrossLeft = Of(before.AcrossLeft, peak.AcrossLeft, now.AcrossLeft);
            s.AcrossRight = Of(before.AcrossRight, peak.AcrossRight, now.AcrossRight);
            s.AcrossKey |= peak.AcrossKey && (s.AcrossLeft > now.AcrossLeft || s.AcrossRight > now.AcrossRight);
            return s;
        }
    }

    /// <summary>
    /// The ride's input rules over a <see cref="RideSnapshot"/>, as TS game/src/sim/Controls.ts update() builds the sim's
    /// Input: keys and stick merged, the stick dead zone, the trigger travel and the tuck and brake depth, jump
    /// plus tuck or brake turned into lean, and press balance. <see cref="RideControls"/> fills the snapshot from the Input System.
    /// </summary>
    public sealed class RideMapping
    {
        /// <summary>Settings > Controls: Stick dead zone and Trigger dead zone (TS padCfg dead, trigDead)</summary>
        public float Dead { get; set; } = 0.12f;
        public float TrigDead { get; set; } = 0.3f;
        /// <summary>Settings > Gameplay > Invert steer</summary>
        public bool InvertSteer { get; set; }

        /// <summary>kept across frames like TS Controls.input: the sim clears JumpReleased when a step consumes it</summary>
        public Input Input { get; } = new Input();
        bool _jumpPrev;
        /// <summary>the keys lean him in a spin on the snow, and till they are let go after it, so S is no brake as it ends</summary>
        bool _leans;

        bool Held(float travel) => travel > TrigDead;

        /// <summary>
        /// How hard a held tuck or brake is asked for (the sim's TuckDepth / BrakeDepth): the travel past the trigger dead
        /// zone rescaled to full, as the stick's axes are, so the depth grows from 0 where the trigger starts to count and
        /// a key or a full pull is 1. Not held, or forced by the stick past half, it is 1: the sim's "1 unless set", which
        /// scripted hands that set only the boolean after Read rely on.
        /// </summary>
        double Depth(float travel, bool fromStick) =>
            fromStick || !Held(travel) ? 1 : Math.Min(1, (travel - TrigDead) / (1 - (double)TrigDead));

        /// <summary>a trigger's depth on the snow and a rail; held in a tuck it may go slack to half the dead zone, for a long run</summary>
        double Across(float travel, bool tucked) =>
            Held(travel) ? Depth(travel, false) : tucked && travel > TrigDead / 2 ? 1e-3 : 0;

        /// <summary>on the snow a trigger answers from the first touch, past a tenth of the dead zone: only noise is less</summary>
        double Touch(float travel) => Math.Max(0, Math.Min(1, (travel - TrigDead / 10) / (1 - TrigDead / 10.0)));

        /// <summary>a worn stick may never read more than this, so it is all the way over from here</summary>
        const double FullTilt = 0.925;
        /// <summary>
        /// how much wider the fore-aft dead zone gets as the stick goes over to a side, and the most it is: a thumb in a hard turn
        /// sits a little forward or back without meaning it
        /// </summary>
        const double SideWidens = 0.25, WidestFore = 0.5;

        /// <summary>a stick axis past `dead`, rescaled so it starts from nothing</summary>
        static double Axis(double value, double dead)
        {
            double past = Math.Abs(value) - dead;
            return past > 0 ? Math.Sign(value) * Math.Min(1, past / (FullTilt - dead)) : 0;
        }

        /// <summary>
        /// This frame's input for rider `r`. Balancing is what TS main sets: on the board, on the snow, Press balance not
        /// Off, so a held press key or jump turns W / S and the stick's fore-aft into balance.
        /// </summary>
        public Input Map(in RideSnapshot s, Rider r)
        {
            bool balancing = !r.IsOnFoot && r.OnGround && r.PressMode != PressMode.Off;
            var i = Input;
            double steer = (Held(s.Right) ? 1 : 0) - (Held(s.Left) ? 1 : 0);
            bool tk = Held(s.Tuck), br = Held(s.Brake), jp = Held(s.Jump);
            // the left stick steers and leans; up / down past half tuck and brake (Input System y is up, the Gamepad API's down)
            double sx = Axis(s.StickX, Dead), padY = Axis(s.StickY, Math.Min(WidestFore, Dead + SideWidens * Math.Abs(s.StickX)));
            if (sx != 0) steer = Math.Max(-1, Math.Min(1, steer + sx));
            bool stickTuck = padY > 0.5, stickBrake = padY < -0.5;
            // the board across a rail. On one that is all they do: a jump charged in a slide pops flat instead of loading an end
            bool swings = Swing.On(r) && !r.IsOnFoot;
            i.AcrossLeft = Across(s.AcrossLeft, swings && r.Triggers.Tucked);
            i.AcrossRight = Across(s.AcrossRight, swings && r.Triggers.Tucked);
            i.SwingLeft = swings ? Touch(s.AcrossLeft) : 0;
            i.SwingRight = swings ? Touch(s.AcrossRight) : 0;
            i.AcrossKey = s.AcrossKey;
            i.TuckButton = tk;
            bool forward = tk, back = br;
            i.Fore = swings ? padY : 0;
            double keys = (tk ? 1 : 0) - (br ? 1 : 0);
            if (swings)
            {
                // a tuck or brake on the same button gives way to the swing (Sim.Swing makes the tuck of the two)
                if (i.AcrossLeft > 0 || i.AcrossRight > 0) { tk = br = false; keys = 0; }
                // on the snow the stick's forward is the way down; with the jump it loads an end, in the air it flips him
                if (r.OnGround && !jp) stickTuck = stickBrake = false;
            }
            else if (r.Grinding && RailAim.Helps(r))
            {
                tk &= i.AcrossRight == 0;
                br &= i.AcrossLeft == 0;
            }
            // a key's Across is not on the trigger that tucks or brakes, so W and S are there beside it
            double ahead = (forward && (i.AcrossRight == 0 || s.AcrossKey) ? 1 : 0) - (back && (i.AcrossLeft == 0 || s.AcrossKey) ? 1 : 0);
            _leans = swings && r.OnGround && (r.Triggers.Flat || _leans && !jp && ahead != 0);
            if (_leans)
            {
                keys = ahead;
                i.Fore = Math.Max(-1, Math.Min(1, padY + keys));
                tk = br = stickTuck = stickBrake = false;
            }
            i.Ahead = br || jp ? 0 : tk || i.AcrossLeft > 0 && i.AcrossRight > 0 ? 1 : Math.Max(0, padY);
            tk |= stickTuck;
            br |= stickBrake;
            if (!jp && _jumpPrev) i.JumpReleased = true;
            _jumpPrev = jp;
            double lean = (Held(s.PressNose) ? 1 : 0) - (Held(s.PressTail) ? 1 : 0);
            i.PressButton = lean;
            i.Steer = steer;
            i.Tuck = tk; i.Brake = br; i.JumpHeld = jp;
            i.TuckDepth = Depth(s.Tuck, stickTuck);
            i.BrakeDepth = Depth(s.Brake, stickBrake);
            // one "get small" key squats on the snow and grabs in the air; the squat-only slot has no default binding
            i.Grab = Held(s.Grab);
            i.Squat = i.Grab || Held(s.Squat);
            i.Skate = Held(s.Skate);
            // while charging a jump, W / S lean forward / back instead of tucking or braking
            if (i.JumpHeld && (i.Tuck || i.Brake))
            {
                // loaded with R1 or L1, the stick balances it
                if (!swings || lean == 0) lean = (i.Tuck ? 1 : 0) - (i.Brake ? 1 : 0);
                i.Tuck = false; i.Brake = false;
            }
            if (InvertSteer) i.Steer = -i.Steer;
            i.Lean = lean;
            // holding a press or a jump, weight forward / back balances it (the sim reads it only while a press or a load runs)
            i.Balance = 0;
            if (balancing && (lean != 0 || i.JumpHeld))
            {
                i.Balance = Math.Max(-1, Math.Min(1, keys + padY));
                i.Tuck = false; i.Brake = false;
            }
            // the body, the camera and the sound read the tuck here; the sim makes it of the two triggers itself
            i.Tuck |= swings && r.OnGround && r.Triggers.Tucked;
            // skating on his own he stands up to push
            if (r.SkateTune.On && r.OneFooted) i.Tuck = false;
            return i;
        }
    }
}
