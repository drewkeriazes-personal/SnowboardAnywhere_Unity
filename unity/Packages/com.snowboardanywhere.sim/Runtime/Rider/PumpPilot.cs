namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The hands of a rider who times every pump well, for the park check, the tests and the stills: down as he comes over
    /// the top, up as the dip pushes back, each a little early since the squat takes a moment.
    /// </summary>
    public sealed class PumpPilot
    {
        /// <summary>how far ahead he acts (s)</summary>
        internal const double Early = 0.17;
        /// <summary>he goes down once the snow there folds his legs past this</summary>
        const double Down = -0.2;

        readonly BodyShape _shape = new BodyShape();
        PumpLegs _ahead;

        /// <summary>whether he holds the squat for the next `dt` s</summary>
        public bool Squat(Rider r, double dt)
        {
            double v = Geom2D.Length(r.Vx, r.Vy);
            if (!r.OnGround || r.InPipe || !(v > 1)) { _ahead = default; return false; }
            double early = Early * v, ux = r.Vx / v, uy = r.Vy / v;
            _shape.Read(r.Pack, r.X + ux * early, r.Y + uy * early, r.Z, ux, uy);
            return Wants(ref _ahead, _shape.Curve, v * dt, dt);
        }

        internal static bool Wants(ref PumpLegs ahead, double curve, double way, double dt)
        {
            ahead.Ride(curve, way, dt, 1, 0);
            return ahead.At < Down;
        }
    }
}
