using System;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A rider and a halfpipe on a hill falling toward +y, the pipe's uphill end at y 20, and what the pipe tests read off them.</summary>
    sealed class PipeRun
    {
        public const double Pitch = 18, Start = 20;
        public readonly PipeShape Pipe;
        public readonly ParkPlane Ground;
        public readonly Rider R;
        public int Falls;
        public string Why = "";

        public PipeRun(string knobs = "", double pitch = Pitch, JumpMode mode = JumpMode.Real)
        {
            Ground = ParkPlane.Falling(pitch);
            Pipe = PipeShape.Build(PipeSpec.Parse(knobs), 0, Start, Ground.groundHeight(0, Start), 0, pitch);
            var edits = new TerrainEdits();
            edits.Add(new PipeSnow(Pipe, (x, y) => Ground.groundHeight(x, y)));
            Ground.Edits = edits;
            R = new Rider(Ground, null) { JumpMode = mode, Pipes = new[] { Pipe }, PressMode = PressMode.Off };
            R.Surface.Groomed = 1;
            R.Fell += why => { Falls++; Why += why + " "; };
        }

        public PipeFrame Frame => Pipe.FrameAt(Pipe.At(R.Pipe.U));
        /// <summary>the true speed down the pipe and across it, the board's yaw and the travel's on the sheet (rad, 0 down the pipe); no
        /// speed across it off the snow</summary>
        public double Down => Frame.Down(R.Vx, R.Vy, R.Vz);
        public double Across => R.OnGround ? Frame.Across(R.Vx, R.Vy, R.Vz) : 0;
        public double Yaw => Frame.FromDrawn(R.Heading);
        public double Travel => Math.Atan2(Across, Down);
        public double Wall => Pipe.At(R.Pipe.U).Wall / Plane.D;
        public double Height => Pipe.At(R.Pipe.U).Height;
        public double True => Geom2D.Length(R.Vx, R.Vy, R.Vz);
        /// <summary>kinetic and height energy per kg (J)</summary>
        public double Energy => True * True / 2 + Tuning.G * R.Z;

        /// <summary>the rider on the snow at (s, u) of the pipe, `speed` m/s at `yaw` on the sheet with the board along it</summary>
        public PipeRun Put(double s, double u, double yaw, double speed)
        {
            var c = Pipe.At(u);
            var f = Pipe.FrameAt(c);
            Pipe.Point(s, c.Across, c.Height, out double x, out double y, out double z);
            R.Reset(x, y, f.ToMap(yaw));
            R.Surface.Groomed = 1;
            R.Z = z;
            f.Velocity(Math.Sin(yaw) * speed, Math.Cos(yaw) * speed, out R.Vx, out R.Vy, out R.Vz);
            R.Speed = speed;
            return this;
        }

        /// <summary>`seconds` of steps under `input`, or until `until` holds after one; the steps taken</summary>
        public int Ride(double seconds, Input input = null, Func<bool> until = null)
        {
            input ??= new Input();
            int n = (int)Math.Round(seconds * 120);
            for (int i = 0; i < n; i++)
            {
                R.Update(Plane.DT, input);
                if (until != null && until()) return i + 1;
            }
            return n;
        }
    }
}
