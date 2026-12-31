using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>what the tracks read of the ground, in pack metres</summary>
    public interface ITrackGround
    {
        /// <summary>the snow height as the terrain draws it (the tracks sit on it)</summary>
        double Height(double x, double y);
        /// <summary>the slope normal, written into `o`</summary>
        double[] Normal(double x, double y, double[] o);
        /// <summary>0..2: rock plus scree the terrain shows at (x, y), height z</summary>
        double Rock(double x, double y, double z);
        /// <summary>0..1: how groomed the snow is and how much canopy stands over it, which say where it is ice</summary>
        (double Groomed, double Canopy) Cover(double x, double y);
    }

    /// <summary>A pack's ground for the tracks: the drawn snow (mogul bumps as the chunks draw them) and the rock it shows.</summary>
    public sealed class TrackGround : ITrackGround
    {
        readonly DemGround _ground;
        readonly DrawnGround _drawn;
        readonly double[] _normal = new double[3], _exposure = new double[2], _cover = new double[2], _mask = new double[4];

        public TrackGround(DemGround ground)
        {
            _ground = ground;
            _drawn = new DrawnGround(ground);
        }

        public double Height(double x, double y) => _drawn.height(x, y);

        public double[] Normal(double x, double y, double[] o) => _ground.groundNormal(x, y, o);

        public (double Groomed, double Canopy) Cover(double x, double y)
        {
            var m = _ground.maskSample(x, y, _mask);
            return m == null ? (0, 0) : (m[2], m[3]);
        }

        /// <summary>exposure rock counts too</summary>
        public double Rock(double x, double y, double z)
        {
            if (_ground.pack.Mask == null) return 0;
            var ex = _ground.exposureAt(x, y, _exposure);
            if (ex[0] < 0.15 && ex[1] < 0.05) return 0;
            var n = _ground.groundNormal(x, y, _normal);
            var c = RockCover.rockCover(ex[0], ex[1], x, z, -y, n[2], _cover);
            return c[0] + c[1];
        }
    }
}
