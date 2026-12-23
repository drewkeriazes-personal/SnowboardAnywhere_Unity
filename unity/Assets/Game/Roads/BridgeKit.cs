using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Roads
{
    /// <summary>
    /// A bridge in real materials: snow on a deck over two beams, concrete under a road and timber under a run, with timber
    /// railings on both. The deck's top is the <see cref="Deck"/> the rider rides and the railings stand where their walls are.
    /// </summary>
    public static class BridgeKit
    {
        public const double RailHigh = 1.1;
        /// <summary>the railings' middle line, in from the deck's edge (m)</summary>
        public const double RailIn = 0.1;
        /// <summary>the deck and the snow on it, the beams, how far both run into each bank, and between posts (m)</summary>
        const double DeckDeep = 0.3, Snow = 0.12, BeamDeep = 1.2, BeamWide = 0.4, BeamIn = 0.6, IntoBank = 2, PostEvery = 2.5;

        static readonly Coat Packed = Coat.Of(Surface.Snow, "#f2f5f8"), Concrete = Coat.Of(Surface.Concrete, "#8a8882"),
            Beams = Coat.Of(Surface.Timber, "#4f3f33"), Railing = Coat.Of(Surface.Timber, "#5f4b3a");

        /// <summary>adds the bridge to `m`, in Unity's axes at pack metres; false for one that ends where it starts, which has no
        /// direction to build along</summary>
        public static bool Add(BuiltMesh m, Deck d, bool road)
        {
            double dx = d.bx - d.ax, dy = d.by - d.ay, dz = d.bz - d.az, plan = Geom2D.Length(dx, dy), length = Geom2D.Length(plan, dz);
            if (!(plan > 1e-6)) return false;
            // the span's own axes: along it, up from its deck, and across it
            var along = new Float3((float)(dx / length), (float)(dz / length), (float)(dy / length));
            var across = new Float3((float)(dy / plan), 0, (float)(-dx / plan));
            var up = BuiltMesh.Cross(across, along);
            if (up.Y < 0) up = -up;
            var middle = new Float3((float)((d.ax + d.bx) / 2), (float)((d.az + d.bz) / 2), (float)((d.ay + d.by) / 2));
            void Piece(double l, double h, double w, double x, double y, double z, Coat coat, double eased = 0) =>
                m.Box(middle + along * (float)x + up * (float)y + across * (float)z, along * (float)l, up * (float)h, across * (float)w,
                    coat, eased);
            var made = road ? Concrete : Beams;
            double whole = length + 2 * IntoBank;
            Piece(whole, Snow, 2 * d.hw, 0, -Snow / 2, 0, Packed);
            Piece(whole, DeckDeep - Snow, 2 * d.hw, 0, -(DeckDeep + Snow) / 2, 0, made);
            foreach (int side in new[] { -1, 1 })
            {
                Piece(whole, BeamDeep, BeamWide, 0, -DeckDeep - BeamDeep / 2, side * (d.hw - BeamIn), made);
                double z = side * (d.hw - RailIn);
                Piece(length, 0.12, 0.12, 0, RailHigh, z, Railing, 0.012);
                Piece(length, 0.1, 0.08, 0, RailHigh / 2, z, Railing, 0.01);
                for (double x = -length / 2; x <= length / 2 + 0.01; x += PostEvery)
                    Piece(0.14, RailHigh, 0.14, x, RailHigh / 2, z, Railing);
            }
            return true;
        }
    }
}
