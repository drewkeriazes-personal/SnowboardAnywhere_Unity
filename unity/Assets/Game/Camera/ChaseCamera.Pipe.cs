using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// The ride cameras in a halfpipe. On the hill they point along the travel, which in a pipe goes from one wall round to the
    /// other on every hit. Here they look down the pipe, turned part of the way to the wall he is going to, and follow him up
    /// and over. All of it goes by one weight, eased in and out with the pipe he is in, and off the pipe nothing changes.
    /// </summary>
    public sealed partial class ChaseCamera
    {
        /// <summary>how fast the pipe's camera comes in and goes out, and its turn to the next wall (1/s)</summary>
        const float PipeEase = 4, PipeTurnRate = 4;
        /// <summary>how far the chase views turn to the wall ahead (rad), all of it from this speed across (m/s)</summary>
        const float PipeTurn = 25 * UnityMath.Deg2Rad, PipeTurnSpeed = 9;
        /// <summary>the chase camera stays this far inside the lips (m), so no wall comes between, and this clear of the snow (m)</summary>
        const float PipeInside = 3, PipeClear = 1.2f;
        /// <summary>where it aims: ahead of him, over his board, and lower by a share of his height over the snow, to a most (m)</summary>
        const float PipeAhead = 4, PipeLookUp = 0.6f, PipeLookDown = 0.35f, PipeLookDownMost = 3;
        /// <summary>
        /// first person looks along where he will be: his velocity less the fall of this long (s) up a wall, plus this much down
        /// the pipe (m/s), which keeps the view steady at the top; the share of that pitch it takes, and its rate (1/s)
        /// </summary>
        const float PipeFall = 0.45f, PipeDownBias = 5, PipePitch = 0.75f, PipePitchRate = 7;
        /// <summary>the share of the wall's angle first person rolls with</summary>
        const float PipeRoll = 0.2f;

        PipeShape _pipe;
        /// <summary>the pipe camera's share; the turn to the wall ahead (rad, + right); first person's pitch and roll (rad)</summary>
        float _pipeW, _pipeTurn, _pipePitch, _pipeRoll;
        /// <summary>first person's way in the pipe, level</summary>
        Float3 _pipeAim;

        void LeavePipe() { _pipe = null; _pipeW = _pipeTurn = _pipePitch = _pipeRoll = 0; }

        /// <summary>the frame's pipe, by place, so a crashed or a replayed rider keeps the view he rode with</summary>
        void FollowPipe(Rider r, float dt)
        {
            double u = 0;
            var p = r.IsOnFoot || _subject.OnLift ? null : PipeRide.Around(r, out u, out _);
            if (p == null)
            {
                if (_pipe == null) return;
                _pipeW *= UnityMath.Exp(-dt * PipeEase);
                if (_pipeW < 0.002f) LeavePipe();
                return;
            }
            _pipe = p;
            _pipeW += (1 - _pipeW) * (1 - UnityMath.Exp(-dt * PipeEase));
            var here = p.At(u);
            p.FromPlan(1, 0, out double dx, out double dy);
            // over the map, so it comes back to straight down the pipe as the wall steepens, and stays there in the air
            float across = (float)(r.Vx * dy - r.Vy * dx);
            if (float.IsNaN(across)) return;
            float turn = PipeTurn * UnityMath.Clamp(across / PipeTurnSpeed, -1, 1);
            _pipeTurn += (turn - _pipeTurn) * (1 - UnityMath.Exp(-dt * PipeTurnRate));

            double steep = Math.Sin(here.Wall);
            double x = r.Vx + dx * PipeDownBias, y = r.Vy + dy * PipeDownBias;
            double z = r.Vz - Tuning.G * PipeFall * steep * steep, flat = Geom2D.Length(x, y);
            if (flat > 1e-3) _pipeAim = new Float3((float)(x / flat), 0, (float)(y / flat));
            float k = 1 - UnityMath.Exp(-dt * PipePitchRate);
            _pipePitch += (PipePitch * (float)Math.Atan2(z, Math.Max(1, flat)) - _pipePitch) * k;
            // he leans off the wall to the middle: across the view a roll, toward the wall no roll at all
            float along = (float)(_pipeAim.X * dx + _pipeAim.Z * dy);
            _pipeRoll += (PipeRoll * (float)here.Wall * along - _pipeRoll) * k;
        }

        /// <summary>the way the chase views face: `hill`, or down the pipe and part of the way to the wall ahead</summary>
        Float3 PipeForward(Float3 hill)
        {
            if (_pipeW == 0) return hill;
            float a = (float)_pipe.Heading + _pipeTurn;
            var pipe = new Float3(UnityMath.Sin(a), 0, UnityMath.Cos(a));
            var way = Float3.LerpUnclamped(hill, pipe, _pipeW).Normalized;
            return way.SqrMagnitude > 0 ? way : pipe;
        }

        /// <summary>the chase camera's place kept in between the lips</summary>
        Float3 PipeKeepInside(Float3 at)
        {
            if (_pipeW == 0) return at;
            var (x, y, _) = WorldFrame.ToPack(at);
            _pipe.Plan(x, y, out _, out double across);
            double most = Math.Max(0, _pipe.HalfWidth - PipeInside);
            _pipe.FromPlan(0, (Math.Clamp(across, -most, most) - across) * _pipeW, out double mx, out double my);
            return at + new Float3((float)mx, 0, (float)my);
        }

        /// <summary>what the chase views look at: him and a little ahead, further down the higher he is</summary>
        Float3 PipeAim(Rider r, Float3 rider, Float3 way)
        {
            PipeRide.Around(r, out _, out double over);
            float down = UnityMath.Min(PipeLookDownMost, PipeLookDown * (float)Math.Max(0, over));
            return rider + way * PipeAhead + Float3.Up * (PipeLookUp - down);
        }

        /// <summary>`hill` with the pipe's value over it by the pipe camera's share</summary>
        float PipeOver(float hill, float pipe) => _pipeW == 0 ? hill : hill + (pipe - hill) * _pipeW;
    }
}
