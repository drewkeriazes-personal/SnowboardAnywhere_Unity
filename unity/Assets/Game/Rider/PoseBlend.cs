using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>The pose table branch a target came from; a change of branch or of facing is a switch</summary>
    public enum PoseBranch { Snow, Air, Crash }

    /// <summary>
    /// The drawn pose's ease toward the target pose (TS BodyPose.ts's final lerpPose), frame-rate independent and with
    /// the table switches inertialized. The ease is a first-order low-pass at a rate (1/s). At a switch the target jumps
    /// (the air table for the riding one), so a plain low-pass would start moving at full speed that frame: the pop. Here
    /// the jump is stored as an offset that cancels it, `off = (last target + off) - new target`, and decays to nothing
    /// as a critically damped spring (Bollo, GDC 2018; Holden, https://theorangeduck.com/page/spring-roll-call), so the
    /// pose leaves the old one with no jump in its speed. The offset over a frame is `(A + B s) e^(-y s)`, so the low-pass
    /// toward `target + offset` is solved exactly over the frame: the same input at 60 and 144 Hz gives the same pose.
    /// </summary>
    public sealed class PoseBlend
    {
        /// <summary>the switch offset's halflife (s)</summary>
        public const float Halflife = 0.1f;
        const float Y = 2 * 0.6931472f / Halflife;

        /// <summary>the drawn pose; the view layers its offsets on it in Settle and takes them back off</summary>
        public Pose Current { get; } = new Pose();
        /// <summary>the switch offset still to decay, and its rate (per s)</summary>
        public Pose Offset { get; } = new Pose();
        readonly Pose _offsetV = new Pose(), _last = new Pose(), _scratch = new Pose();
        PoseBranch _branch;
        float _facing;
        bool _live;

        public PoseBlend(Pose start) => Current.Copy(start);

        /// <summary>start from `to` with no offset (a rebuilt rig, TS rebuild())</summary>
        public void Reset(Pose to)
        {
            Current.Copy(to);
            Clear();
        }

        /// <summary>drop the offset and forget the last target, so the next step is no switch (after the ragdoll)</summary>
        public void Clear()
        {
            Offset.Scale(0);
            _offsetV.Scale(0);
            _live = false;
        }

        /// <summary>
        /// one frame: ease toward `target`, built on `branch` with the rig drawn facing `facing`, at `rate` (1/s) over `dt`
        /// </summary>
        public void Step(Pose target, PoseBranch branch, float facing, float rate, float dt)
        {
            if (_live && (branch != _branch || facing != _facing))
            {
                Offset.Add(_last, 1);
                Offset.Add(target, -1);
            }
            _live = true; _branch = branch; _facing = facing;
            _last.Copy(target);
            // x' = T + (x - T) e^(-k dt) + k e^(-k dt) * integral of e^(k s) off(s) ds over the frame, with
            // off(s) = (off + (v + y off) s) e^(-y s)
            // in double: q is a small difference of two larger terms
            double h = dt, ek = System.Math.Exp(-rate * h), c = rate - Y, p, q;
            if (System.Math.Abs(c * h) < 1e-4) { p = h + c * h * h / 2; q = h * h / 2 + c * h * h * h / 3; }
            else { double ec = System.Math.Exp(c * h); p = (ec - 1) / c; q = ec * (h / c - 1 / (c * c)) + 1 / (c * c); }
            Current.Scale((float)ek);
            Current.Add(target, (float)(1 - ek));
            Current.Add(Offset, (float)(rate * ek * (p + Y * q)));
            Current.Add(_offsetV, (float)(rate * ek * q));
            Decay(dt);
        }

        /// <summary>Holden's decay_spring_damper_exact on the offset and its rate</summary>
        void Decay(float dt)
        {
            float e = Mathf.Exp(-Y * dt);
            _scratch.Copy(Offset);
            Offset.Scale(e * (1 + Y * dt));
            Offset.Add(_offsetV, e * dt);
            _offsetV.Scale(e * (1 - Y * dt));
            _offsetV.Add(_scratch, -e * Y * Y * dt);
        }
    }
}
