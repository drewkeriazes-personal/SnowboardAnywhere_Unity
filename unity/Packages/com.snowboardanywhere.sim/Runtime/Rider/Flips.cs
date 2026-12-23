using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// R1 and L1 as flips, with L2 and R2 on the board: held in the air R1 takes him over forward and L1 back, and let go he opens up.
    /// Pressed as a jump charges they load it, as the stick does. An end he was pressing on the snow already stays a press until it
    /// is let up, over a lip and all. Unity-only (no TS twin).
    /// </summary>
    static class Flips
    {
        /// <summary>pressed this shortly (s) before the jump was held, it was meant for the jump</summary>
        const double Before = 0.15;

        /// <summary>the press button's and the stick's fore-aft in this step's `i`: a load, a flip, or a press left alone</summary>
        internal static void Read(Rider r, Input i, double dt)
        {
            var s = r.Triggers;
            bool pressed = i.PressButton != 0;
            if (!pressed) { s.PressFor = 0; s.Kept = false; }
            else if (r.Grinding || r.OnGround && !i.JumpHeld)
            {
                s.PressFor += dt;
                s.Kept = r.Grinding || s.PressFor > Before;
            }
            Stick(r, i);
            if (r.OnGround || !pressed || s.Kept || AirSwing.Railed(r)) return;
            i.Tuck = i.PressButton > 0; i.Brake = i.PressButton < 0;
            // flipped with it still down, he does not land on that end
            if (r.FlipLoaded) r.PressLock = Geom2D.Sign(i.PressButton);
        }

        /// <summary>
        /// The stick held the way it was on the snow is still where he was going: in a jump it neither loads nor flips him. It has to
        /// come back first.
        /// </summary>
        static void Stick(Rider r, Input i)
        {
            var s = r.Triggers;
            if (Math.Abs(i.Fore) <= Swing.Push || i.Fore * s.Pushed < 0) s.Pushed = 0;
            else if (r.OnGround && !i.JumpHeld && r.JumpCharge == 0) s.Pushed = Math.Sign(i.Fore);
            if (s.Pushed == 0) return;
            if (!r.OnGround) i.Tuck = i.Brake = false;
            else if (i.JumpHeld && i.PressButton == 0) i.Lean = 0;
        }
    }
}
