using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>One frame of the ride for PadFeedback (TS PadFxFrame).</summary>
    public struct PadFxFrame
    {
        public Rider rider;
        /// <summary>the rider is on the board on the snow (not on a lift, unstrapped, frozen or in a menu)</summary>
        public bool riding;
        /// <summary>metres to the nearest Outrun monster while a chase runs, else +Infinity</summary>
        public double monsterDist;
        /// <summary>goggle lens colour, 0xRRGGBB</summary>
        public int lens;
    }

    /// <summary>
    /// U-79: what the controller does back, ported from TS sim/PadFeedback.ts (FEAT-137). A thump on landings (by
    /// landingShock), a buzz on a crash, a texture on rock or scree, bumps at speed (the board's vertical jolt), a press
    /// being balanced (a hum that beats faster and harder toward either end), a landing his straight legs would not take, a tick at each time-trial checkpoint, the
    /// Outrun monster's footfalls. Lightbar: the goggle lens colour, pulsing red as the monster closes, flashing green on a
    /// time-trial best. Triggers: L2 (brake) resists harder the more the edge digs, R2 (tuck) clicks near the top;
    /// where they swing the board, both stiffen where the dig starts.
    /// The ride feeds it Update each frame (Idle in menus, Stop at the end); rumble goes to the DualSense when it is live,
    /// else to `fallbackRumble` (the Input System's motors for any other pad).
    /// </summary>
    public sealed class PadFeedback
    {
        sealed class Effect { public double t, dur, strong, weak; }

        /// <summary>bumps: the board's vertical jolt (m/s^2, smoothed) where the rumble starts, and how much more is full</summary>
        public const double BUMP_A0 = 7, BUMP_A1 = 30;
        /// <summary>regular riding (bumps, chop, rock) is a background texture: this share of full</summary>
        public const double RIDE_RUMBLE = 0.35;
        /// <summary>press: the share of the balance range where the warning starts</summary>
        const double PRESS_WARN = 0.35;
        /// <summary>
        /// Realistic's balance: the beat from just out of the green to going over (1/s); how strong it is there, as the red nears and
        /// starts, and at the end; and what of it lasts between beats
        /// </summary>
        const double BeatSlow = 2.5, BeatFast = 11, Faint = 0.12, Warned = 0.35, Alarmed = 0.65, Rest = 0.2, RestRed = 0.6;
        /// <summary>the light motor's share on the heavy one, which is felt more, and what the hand away from the fall gets of it</summary>
        const double HeavyShare = 0.8, FarHand = 0.3;
        /// <summary>coming down too hard on straight legs: both hands, this many beats a second</summary>
        const double LowBeat = 8;
        /// <summary>a press held, all well</summary>
        const double Hum = 0.07;
        static double Smooth(double a, double b, double x) { double t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }
        static readonly byte[] RIGHT_CLICK = DualSenseReports.TriggerWeapon(2, 4, 3), OFF = DualSenseReports.TriggerOff();
        /// <summary>the triggers swing the board: free to where it is across, four fifths of the pull, then stiffer as the edge bites</summary>
        static readonly byte[] BiteFrom = DualSenseReports.TriggerFeedback(8, 4, 7);
        static readonly byte[][] LEFT_FX = BuildLeft();
        static byte[][] BuildLeft() { var a = new byte[8][]; for (int i = 0; i < 8; i++) a[i] = DualSenseReports.TriggerFeedback(1, 1 + i); return a; }

        /// <summary>0 (off) .. 1</summary>
        public double strength = 0.8;
        public bool triggers, lightbar = true;
        /// <summary>the DualSense extras, or null</summary>
        public IPadOutput pad;
        /// <summary>rumble for any other pad (strong, weak), sent when it changes</summary>
        public Action<double, double> fallbackRumble;
        /// <summary>the rock texture's grit (TS Math.random)</summary>
        public Func<double> random = new Random().NextDouble;

        readonly List<Effect> pulses = new List<Effect>();
        double jolt, prevShock, prevCrash, vzPrev = double.NaN, bumpEnv, prevChop, pressPhase, lowPhase, flashT, t;
        bool prevPressing;
        int prevQuarters;
        double lastStrong = -1, lastWeak = -1;
        readonly byte[] rgb = new byte[3];

        /// <summary>One-shot effect, magnitudes 0..1.</summary>
        public void Pulse(double durS, double strong, double weak)
        {
            if (pulses.Count > 8) pulses.RemoveAt(0);
            pulses.Add(new Effect { dur = durS, strong = strong, weak = weak });
        }

        /// <summary>a time-trial start or checkpoint (a tick), or the finish (a best flashes the lightbar green)</summary>
        public void TrialEvent(bool finish, bool isBest = false)
        {
            if (!finish) Pulse(0.05, 0, 0.55);
            else { Pulse(0.09, 0.2, 0.7); if (isBest) flashT = 2.5; }
        }

        /// <summary>Outrun: a monster's foot came down `dist` m away</summary>
        public void Footfall(double dist)
        {
            double k = Math.Max(0, 1 - dist / 120);
            if (k > 0) Pulse(0.1 + 0.08 * k, 0.15 + 0.85 * k * k, 0.1 * k);
        }

        /// <summary>The time trial's news (TS listen): the start and each checkpoint tick, the finish thumps, a best flashes.</summary>
        public void OnTrial(TrialEvent e)
        {
            if (e.kind == TrialEventKind.start || e.kind == TrialEventKind.split) TrialEvent(false);
            else if (e.kind == TrialEventKind.finish) TrialEvent(true, e.isBest);
        }

        /// <summary>Outrun's news (TS listen): only a monster's footfall rumbles.</summary>
        public void OnOutrun(OutrunEvent e)
        {
            if (e.kind == OutrunEventKind.footfall && e.m != null) Footfall(e.m.dist);
        }

        /// <summary>Per frame while the game runs.</summary>
        public void Update(double dt, PadFxFrame f)
        {
            t += dt;
            var r = f.rider;
            // landings: a real landing thumps in full; the small touchdowns between bumps and rollers are riding texture
            if (r.LandingShock > prevShock + 0.05)
            {
                double s = Math.Min(1, r.LandingShock), k = RIDE_RUMBLE + (1 - RIDE_RUMBLE) * Smooth(0.25, 0.6, s);
                Pulse(0.08 + 0.16 * s, k * (0.25 + 0.75 * s), k * (0.2 + 0.4 * s));
            }
            prevShock = r.LandingShock;
            if (r.Crashed > 0 && prevCrash <= 0) Pulse(0.35, 1, 0.8);
            prevCrash = r.Crashed;
            // textures: rock and scree under the board (a gritty high buzz)
            double ts = 0, tw = 0;
            bool onSnow = f.riding && r.OnGround && !r.IsOnFoot && !r.Grinding;
            if (onSnow && r.Speed > 1)
            {
                double v = Math.Min(1, r.Speed / 18), rock = Math.Min(1, r.Surface.Rock + 0.6 * r.Surface.Scree);
                if (rock > 0.05) { tw += RIDE_RUMBLE * rock * v * (0.35 + 0.35 * random()); ts += RIDE_RUMBLE * 0.25 * rock * v; }
            }
            // bumps at speed: the rate of change of the surface's vertical speed, smoothed over about 70 ms
            if (onSnow && dt > 0)
            {
                if (!double.IsNaN(vzPrev)) jolt += (Math.Abs(r.Vz - vzPrev) / dt - jolt) * Math.Min(1, dt * 15);
                vzPrev = r.Vz;
            }
            else { vzPrev = double.NaN; jolt *= Math.Exp(-dt * 15); }
            // none on groomed snow (the elevation model's own undulation under a groomer read as bumps at speed)
            double rough = 1 - Smooth(0.3, 0.7, r.Surface.Groomed);
            double bump = onSnow ? Math.Pow(Math.Max(0, Math.Min(1, (jolt - BUMP_A0) / BUMP_A1)), 0.7) * Math.Min(1, r.Speed / 8) * rough : 0;
            bumpEnv = Math.Max(bumpEnv * Math.Exp(-dt * 10), bump);
            double be = bumpEnv * rough;
            ts += RIDE_RUMBLE * 0.8 * be; tw += RIDE_RUMBLE * 0.25 * be;
            // chop: each rattle of the board in tracked-out snow
            if (onSnow && r.Chop > prevChop + 0.05) { double c = Math.Min(1, (r.Chop - prevChop) * 2); Pulse(0.06, RIDE_RUMBLE * 0.25 * c, RIDE_RUMBLE * 0.45 * c); }
            prevChop = r.Chop;
            // a press being balanced: a hum, then a beat that quickens and hardens toward either end; the heavy motor toward
            // the loaded end catching (a slam), the light one toward the board dropping flat
            bool real = r.JumpMode == JumpMode.Real;
            if (onSnow && r.Pressing && !prevPressing) Pulse(0.06, 0.15, 0.3);
            if (real) Balance(dt, f.riding ? Tipping.Held(r) : default, ref ts, ref tw);
            else if (onSnow && r.Pressing)
            {
                double over = r.PressBalance * r.PressDir, warn = Smooth(PRESS_WARN, 1, Math.Abs(over));
                pressPhase += dt * (1.5 + 8.5 * warn);
                double beat = Math.Pow(0.5 + 0.5 * Math.Sin(pressPhase * Math.PI * 2), 2);
                tw += 0.07;
                if (over > 0) ts += warn * (0.25 + 0.6 * beat); else tw += warn * (0.25 + 0.6 * beat);
            }
            if (f.riding && LandingAim.GetLow(r))
            {
                double beat = Warned * (0.5 + 0.5 * Math.Cos(lowPhase * Math.PI * 2)); // from its top, so it is felt at once
                lowPhase += dt * LowBeat;
                ts += HeavyShare * beat; tw += beat;
            }
            else lowPhase = 0;
            if (prevPressing && !(onSnow && r.Pressing) && r.Crashed <= 0) Pulse(0.08, 0.1, 0.35); // the board settles back flat
            prevPressing = onSnow && r.Pressing;
            // the board passing each quarter turn on a rail: a tick, so he can feel where it is
            if (f.riding && r.Rail.Quarters != prevQuarters) Pulse(0.05, 0.35, 0.6);
            prevQuarters = r.Rail.Quarters;
            // combine
            double sm = ts, wm = tw;
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                var p = pulses[i];
                p.t += dt;
                if (p.t >= p.dur) { pulses.RemoveAt(i); continue; }
                sm = Math.Max(sm, p.strong); wm = Math.Max(wm, p.weak);
            }
            Output(Math.Min(1, sm * strength), Math.Min(1, wm * strength));
            Extras(dt, f);
        }

        /// <summary>
        /// Realistic's press or rail: nothing in the green, a light slow beat in the amber, a hard fast one in the red. On a rail it is in
        /// the hand he falls toward, the other only following; in a press the heavy motor is the end that catches, the light one the drop
        /// </summary>
        void Balance(double dt, in Tipping tip, ref double strong, ref double weak)
        {
            if (!tip.On) { pressPhase = 0; return; }
            if (!tip.Across) weak += Hum;
            double near = tip.Near;
            if (!(near > 0)) { pressPhase = 0; return; }
            pressPhase += dt * (BeatSlow + (BeatFast - BeatSlow) * near);
            // from its top, so the first one is felt at once
            double beat = Math.Pow(0.5 + 0.5 * Math.Cos(pressPhase * Math.PI * 2), 2), red = Smooth(0.44, 0.54, near);
            double much = Faint + (Warned - Faint) * Math.Min(1, 2 * near)
                + red * (Alarmed - Warned + (1 - Alarmed) * Math.Max(0, 2 * near - 1)), rest = Rest + (RestRed - Rest) * red;
            double k = much * (rest + (1 - rest) * beat) * tip.Alarm / near;
            bool heavy = tip.Across ? tip.At < 0 : tip.End != TipEnd.Off;
            strong += HeavyShare * k * (heavy ? 1 : FarHand);
            weak += k * (heavy ? FarHand : 1);
        }

        /// <summary>Paused or in a menu: no rumble, triggers off.</summary>
        public void Idle()
        {
            pulses.Clear();
            Output(0, 0);
            if (pad != null && pad.Connected) { pad.SetTriggers(OFF, OFF); pad.Flush(); }
        }

        /// <summary>Session over.</summary>
        public void Stop() { Idle(); prevShock = 0; prevCrash = 0; vzPrev = double.NaN; jolt = bumpEnv = 0;
            prevPressing = false; prevChop = pressPhase = lowPhase = 0; }

        /// <summary>the rumble sent last (0..1) and where it went: the `-debug pad` overlay</summary>
        public double StrongNow { get; private set; }
        public double WeakNow { get; private set; }
        public string RumbleStatus { get; private set; } = "nothing sent yet";

        void Output(double strong, double weak)
        {
            StrongNow = strong;
            WeakNow = weak;
            if (pad != null && pad.Live) { pad.SetRumble(strong, weak); RumbleStatus = "DualSense (native HID)"; return; }
            RumbleStatus = fallbackRumble == null ? "no rumble out" : "Input System motors";
            if (fallbackRumble == null) return;
            bool off = strong < 0.02 && weak < 0.02;
            if (off) { if (lastStrong > 0 || lastWeak > 0) { fallbackRumble(0, 0); lastStrong = lastWeak = 0; } return; }
            if (Math.Abs(strong - lastStrong) <= 0.08 && Math.Abs(weak - lastWeak) <= 0.08) return;
            lastStrong = strong; lastWeak = weak;
            fallbackRumble(strong, weak);
        }

        void Extras(double dt, PadFxFrame f)
        {
            if (pad == null || !pad.Connected) return;
            var r = f.rider;
            if (!lightbar) { rgb[0] = rgb[1] = rgb[2] = 0; pad.SetLight(rgb); }
            else
            {
                const double dim = 0.55;
                double cr = ((f.lens >> 16) & 0xff) * dim, cg = ((f.lens >> 8) & 0xff) * dim, cb = (f.lens & 0xff) * dim;
                if (f.monsterDist < 90)
                {
                    double c = 1 - f.monsterDist / 90, rate = 1 + 5 * c, k = c * (0.55 + 0.45 * Math.Sin(t * rate * Math.PI * 2));
                    cr += (255 - cr) * k; cg *= 1 - k; cb *= 1 - k;
                }
                if (flashT > 0)
                {
                    flashT -= dt;
                    if ((int)Math.Floor(flashT * 8) % 2 == 0) { cr = 20; cg = 255; cb = 60; }
                }
                rgb[0] = (byte)DualSenseReports.JsRound(cr); rgb[1] = (byte)DualSenseReports.JsRound(cg); rgb[2] = (byte)DualSenseReports.JsRound(cb);
                pad.SetLight(rgb); // SetLight copies the values
            }
            // adaptive triggers: quantised so a report goes out only when the feel changes
            if (!triggers || !f.riding || r.IsOnFoot) pad.SetTriggers(OFF, OFF);
            else if (Swing.On(r)) { var fx = r.Grinding ? OFF : BiteFrom; pad.SetTriggers(fx, fx); }
            else
            {
                double dig = r.OnGround ? Math.Min(1, Math.Max(r.Scrape * 1.4, r.BrakeAmt * 0.35)) : 0;
                pad.SetTriggers(LEFT_FX[(int)DualSenseReports.JsRound(7 * dig)], RIGHT_CLICK);
            }
            pad.Flush();
        }
    }
}
