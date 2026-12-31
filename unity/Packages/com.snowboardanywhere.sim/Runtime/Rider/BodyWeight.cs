using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Where his balance has taken his weight, and where he is pushing it with the stick, for the drawn body, in the board's
    /// frame: + across to its right, + along to its nose, each -1 to 1. Realistic only. Nothing in the ride reads it.
    /// </summary>
    public readonly struct BodyWeight
    {
        /// <summary>how much of it shows in a slide on the snow or at the limit of the grip, where he has no meter to keep</summary>
        const double Faint = 0.35;
        /// <summary>and of his weight going over to the other edge, at its furthest ahead of the board</summary>
        const double Goes = 0.6;
        /// <summary>the edge catch's chance a second that is as good as down</summary>
        const double CatchFull = 3;
        /// <summary>the least a balancing act asks of him, the same for the hardest there is, and a slide on the snow</summary>
        const double Least = 0.3, Hard = 0.8, Sliding = 0.12;

        /// <summary>where the balance is, and where his own weight is, which pulls it (<see cref="BalanceWeight"/>)</summary>
        public readonly double Across, Along, PushAcross, PushAlong;
        /// <summary>how hard he works at it: 0 just riding, <see cref="Least"/> an easy press or rail, 1 all he has</summary>
        public readonly double Work;

        /// <summary>how near he is to going over (<see cref="Tipping.Near"/>)</summary>
        public readonly double Near;

        internal BodyWeight(double across, double along, double pushAcross, double pushAlong, double work, double near = 0)
        {
            Near = near;
            Across = across; Along = along; PushAcross = pushAcross; PushAlong = pushAlong; Work = work;
        }

        /// <summary>of the step just taken</summary>
        public static BodyWeight Of(Rider r)
        {
            if (r.JumpMode != JumpMode.Real || r.Discipline != Discipline.Board || r.Crashed > 0 || r.Unstrapped) return default;
            if (r.Grinding)
            {
                double cue = Math.Min(1, r.GrindTune.Cue), off = r.BoardYaw - r.TravelYaw, b = r.Rail.Balance * cue, push = r.Rail.Corr * cue;
                return cue <= 0 ? default : new BodyWeight(b * Math.Cos(off), b * Math.Sin(off), push * Math.Cos(off),
                    push * Math.Sin(off), Act(r, b),
                    Tipping.Held(r).Near);
            }
            if (r.Triggers.Flat)
            {
                double thrown = r.Triggers.Soon, off = r.Triggers.Turned;
                return new BodyWeight(-Math.Sin(off) * thrown, Math.Cos(off) * thrown, 0, 0, Act(r, thrown), Tipping.Held(r).Near);
            }
            // a hop rides a press through; any other air has nothing to balance on
            if (r.Pressing)
            {
                double thrown = Faint * Math.Min(1, r.Triggers.Hang), off = r.Triggers.Turned;
                return new BodyWeight(-Math.Sin(off) * thrown, Clamp(r.PressBalance + Math.Cos(off) * thrown), 0, r.PbCorr, Act(r,
                    r.PressBalance),
                    Tipping.Held(r).Near);
            }
            return r.OnGround && r.Speed > 1 ? OnTheSnow(r) : default;
        }

        /// <summary>
        /// on an edge, his weight shows as far as it is ahead of the board on its way over to the other (<see cref="EdgeShift"/>).
        /// Board across: the stick moves his weight over it, as it bends his line. An edge about to let go sits him down on it, and
        /// one about to catch throws him over the side that leads
        /// </summary>
        static BodyWeight OnTheSnow(Rider r)
        {
            double slide = Geom2D.SmoothStep(r.BrakeAmt, 0, 1), off = r.BoardYaw - Math.Atan2(r.Vx, r.Vy);
            double side = r.BrakeAmt > 0.5 ? r.BrakeSide : Geom2D.Sign(r.Edge);
            double goes = side * Math.Min(1, r.Washout) - Math.Sin(off) * Math.Min(1, r.CatchRisk / CatchFull);
            double push = Faint * slide * r.WeightAcross.At + Goes * (1 - slide) * EdgeShift.Lead(r);
            double danger = Math.Min(1, Math.Abs(goes));
            return new BodyWeight(Faint * Clamp(goes), 0, push * Math.Cos(off), push * Math.Sin(off), Math.Max(Sliding * slide, Faint * danger));
        }

        /// <summary>what he is trying sets how hard he works while all is well, the balance the rest of it</summary>
        static double Act(Rider r, double balance)
        {
            double least = Least + (Hard - Least) * Clamp((r.Difficulty - 1) / (BalanceTask.Most - 1));
            return least + (1 - least) * Geom2D.SmoothStep(Math.Abs(balance), 0.2, 1);
        }

        static double Clamp(double v) => Math.Max(-1, Math.Min(1, v));
    }
}
