namespace SnowboardAnywhere.Sim
{
    /// <summary>A pack's ground and the bumps its terrain mesh draws.</summary>
    public sealed class PackBumps : IBumpGround
    {
        readonly DemGround _ground;
        readonly DrawnGround _drawn;
        readonly double[] _line = new double[1];

        public PackBumps(DemGround ground)
        {
            _ground = ground;
            _drawn = new DrawnGround(ground);
        }

        public double MogulAmp(double x, double y) =>
            _ground.mogulAmp(x, y, false, _line) + BumpAbsorb.FullField * _ground.SoftBumps(x, y);
        public double BumpAt(double x, double y) => _ground.bumpAt(x, y);
        public double TerrainHeight(double x, double y) => _ground.terrainHeight(x, y);
        public double BumpError(double x, double y) => _drawn.bumpError(x, y);
    }
}
