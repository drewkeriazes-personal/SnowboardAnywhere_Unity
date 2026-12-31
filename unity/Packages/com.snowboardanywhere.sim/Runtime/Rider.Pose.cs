using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The rider's drawn pose: the last two fixed steps kept, and the blend between them swapped in for drawing.</summary>
    public sealed partial class Rider
    {
        /// <summary>how far the frame is into the next step, 0 to 1 (<see cref="RideSteps"/>; <see cref="Update"/> sets its own)</summary>
        public double Alpha { set => _alpha = value; }

        /// <summary>
        /// Draw from here: at the start of a step that moves him (his own, a lift's), or on one he stands through, so he does
        /// not swing between his last two steps.
        /// </summary>
        public void KeepPose()
        {
            _prev[0] = X; _prev[1] = Y; _prev[2] = Z; _prev[3] = Heading; _prev[4] = BoardYaw;
        }

        /// <summary>draw to here: the step has placed him</summary>
        public void TakePose()
        {
            _end[0] = X; _end[1] = Y; _end[2] = Z; _end[3] = Heading;
        }

        /// <summary>put down here: nothing to blend from</summary>
        public void SnapPose()
        {
            KeepPose();
            TakePose();
        }

        /// <summary>placed by something other than a step since the last one (a teleport, a rewind)</summary>
        bool MovedOutside => X != _end[0] || Y != _end[1] || Z != _end[2] || Heading != _end[3];

        /// <summary>
        /// Swap in the pose interpolated between the last two physics steps for drawing (call RestoreSimPose after).
        /// Big heading jumps (fakie flip, landing snap) are not blended.
        /// </summary>
        public void ApplyRenderPose()
        {
            if (_posed) return;
            _posed = true;
            double[] s = _stash, p = _prev;
            double a = _alpha;
            s[0] = X; s[1] = Y; s[2] = Z; s[3] = Heading; s[4] = BoardYaw;
            if (MovedOutside) return;
            X = p[0] + (s[0] - p[0]) * a; Y = p[1] + (s[1] - p[1]) * a; Z = p[2] + (s[2] - p[2]) * a;
            double dh = s[3] - p[3];
            if (Math.Abs(dh) < 1) Heading = p[3] + dh * a;
            double db = s[4] - p[4];
            if (Math.Abs(db) < 1) BoardYaw = p[4] + db * a;
        }

        public void RestoreSimPose()
        {
            if (!_posed) return;
            _posed = false;
            var s = _stash;
            X = s[0]; Y = s[1]; Z = s[2]; Heading = s[3]; BoardYaw = s[4];
        }
    }
}
