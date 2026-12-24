using System;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>what a wall's grid draws in each bay (World/Shaders/Facade.hlsl counts them the same way)</summary>
    public enum FacadeKind { None, Casement, Shop, DoubleHung, Cabin, Shuttered, Railing, WindowWall }

    /// <summary>what runs up both ends of a wall</summary>
    public enum Corners { None, Boards, Quoins }

    /// <summary>the paints of a building's joinery: surrounds and corners, window frames, shutters and doors</summary>
    public readonly struct Joinery
    {
        public readonly Coat Trim, Sash, Leaf;

        public Joinery(string trim, string sash, string leaf)
        {
            Trim = Coat.Of(Surface.Enamel, trim); Sash = Coat.Of(Surface.Enamel, sash); Leaf = Coat.Of(Surface.Enamel, leaf);
        }
    }

    /// <summary>
    /// The windows of one wall, drawn by the shader from the wall's own uv (metres from its left end, and over the ground).
    /// It is the same at every corner of the wall and travels in the second uv as four half floats, which hold whole numbers
    /// up to 2048 exactly. A bay of 0 is no wall: every other built mesh.
    /// </summary>
    public readonly struct Facade
    {
        public const int MostBays = 63, Seeds = 32;

        /// <summary>the joinery a wall picks by number; read by the shader as a global</summary>
        public static readonly Joinery[] Paints =
        {
            new Joinery("#d9d3c5", "#dedad0", "#4a3022"), // pale stone surrounds, white sashes
            new Joinery("#8b857a", "#d8d4ca", "#7a332c"), // weathered grey timber, red shutters
            new Joinery("#5b4434", "#cfc8ba", "#46573f"), // dark timber, green shutters
            new Joinery("#d6d1c4", "#d6d1c4", "#6d3329"), // white boards
            new Joinery("#7c382c", "#cfc8ba", "#5d2b23"), // barn red
            new Joinery("#4c5a4c", "#d2ccbd", "#3d4a3e"), // forest green
            new Joinery("#6e4a2f", "#4a3426", "#5a3a25"), // honey timber
            new Joinery("#3f3a36", "#3a3633", "#4a3527"), // dark bronze
            new Joinery("#8d8f8d", "#75787a", "#5f6468"), // grey steel
        };

        /// <summary>how wide a bay is and how high a storey, m</summary>
        public readonly double Bay, High;
        public readonly FacadeKind Kind;
        public readonly Corners Corners;
        public readonly int Bays, Paint, Seed;

        public Facade(FacadeKind kind, double bay, double high, int bays = 1, int paint = 0, Corners corners = Corners.None, int seed = 0)
        {
            (Kind, Bay, High, Bays) = (kind, bay, high, Math.Min(MostBays, bays));
            (Paint, Corners, Seed) = (paint, corners, (int)((uint)seed % Seeds));
        }

        public float Code => (int)Kind + 16 * Paint + 256 * (int)Corners;
        public float Ends => 32 * Bays + Seed;

        public bool Door(int bay, int storey) => Kind == FacadeKind.Shop && storey == 0 && Bays > 3 && bay == Bays / 2;

        /// <summary>a bay's opening: half its width, its foot and head over the floor and its surround's width, as the shader
        /// draws it</summary>
        public (double half, double foot, double head, double around) Opening(int bay, int storey)
        {
            double head = Math.Min(Kind == FacadeKind.WindowWall ? 9 : Kind == FacadeKind.Shop ? 2.55
                : Kind == FacadeKind.DoubleHung ? 2.35 : Kind == FacadeKind.Cabin ? 2.05 : 2.4, High - 0.42);
            switch (Kind)
            {
                case FacadeKind.Shop:
                    double half = Math.Min(0.95, Bay / 2 - 0.4);
                    return Door(bay, storey) ? (Math.Min(half, 0.85), 0.02, head, 0.15) : (half, 0.6, head, 0.15);
                case FacadeKind.DoubleHung: return (0.46, 0.75, head, 0.13);
                case FacadeKind.Cabin: return (0.45, 1.05, head, 0.11);
                case FacadeKind.WindowWall: return (Bay / 2 - 0.6, 0.45, head, 0.2);
                default: return (0.62, 0.85, head, 0.15);
            }
        }
    }
}
