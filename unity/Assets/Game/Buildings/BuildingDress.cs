using System;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>what a building is for and where it stands, by its pack's tags, size and height on the mountain</summary>
    public enum BuildingStyle { Mountain, Village, Residential, Hut, Utility }

    /// <summary>a resort's way of building: Vail's stucco, stone and dark timber, Breckenridge's painted boards and logs, and a
    /// quiet mix for a resort with no photos studied (docs/research/real-structures.md)</summary>
    public enum BuildingRegion { Mixed, Vail, Breckenridge }

    /// <summary>
    /// One building's materials, colours and trimmings. Picked by its place, use and position, so a building looks the same on
    /// every visit whatever order the pack lists it in.
    /// </summary>
    public sealed class BuildingDress
    {
        static Coat Stucco(string c) => Coat.Of(Surface.Stucco, c);
        static Coat Boards(string c) => Coat.Of(Surface.Siding, c);
        static Coat Logs(string c) => Coat.Of(Surface.Timber, c);
        static Coat Stone(string c) => Coat.Of(Surface.Stone, c);

        static readonly Coat[]
            VailStucco = { Stucco("#cbb084"), Stucco("#d8d1c2"), Stucco("#cfc4ae"), Stucco("#a9aca4"), Stucco("#bfae92"),
                Stucco("#dad5ca"), Stucco("#9c7767"), Stucco("#c8bca4") },
            VailHomes = { Stucco("#cfc4ae"), Boards("#7a5b42"), Stucco("#b7ab98"), Boards("#6a5443"), Boards("#8a6b4d"),
                Stucco("#c4b190") },
            BreckBoards = { Boards("#c9b78d"), Boards("#7e8d96"), Boards("#8d9880"), Boards("#d3cbb6"), Boards("#8c685a"),
                Boards("#9b9992"), Boards("#b59f78"), Boards("#6f7f78"), Boards("#a98f6d") },
            MixedWalls = { Boards("#8a765f"), Boards("#7a7f7c"), Boards("#9c8a70"), Stucco("#c2b6a0"), Boards("#6b5646"),
                Stucco("#ada492"), Boards("#a39c8c") },
            LodgeWalls = { Boards("#8a6443"), Logs("#9a7450"), Boards("#74543a"), Boards("#7d6a55") },
            Cabins = { Logs("#8a6646"), Logs("#75563d"), Boards("#6b4f3a"), Boards("#7f6f5f") },
            Sheds = { Coat.Of(Surface.Ribbed, "#9c9a90"), Coat.Of(Surface.Ribbed, "#8a8f8e"), Coat.Of(Surface.Ribbed, "#a39680"),
                Boards("#8b7c68") },
            Stones = { Stone("#aea698"), Stone("#969188"), Stone("#a39684") };

        static readonly Coat DarkTimber = Coat.Of(Surface.Timber, "#5b4434"), GreyTimber = Coat.Of(Surface.Timber, "#7f7a70"),
            HoneyTimber = Coat.Of(Surface.Timber, "#84592f");

        /// <summary>the foundation, the ground floor (where it is its own), the walls and the gables</summary>
        public readonly Coat Base, Floor, Wall, Gable;
        /// <summary>beams, brackets and the eaves' edge; a balcony's boards; the underside of the eaves</summary>
        public readonly Coat Timber, Railing, Soffit;
        /// <summary>the ground floor stands in its own material, a full storey high</summary>
        public readonly bool OwnFloor;
        public readonly bool Balconies, Chimney, Dormers, Truss;
        public readonly FacadeKind Ground, Upper;
        public readonly Corners Corners;
        /// <summary>into <see cref="Facade.Paints"/></summary>
        public readonly int Paint;
        public readonly int Seed;
        /// <summary>a bay's least width, the eaves' reach and the snow's depth on a pitched roof, m</summary>
        public readonly double Bay, Eaves, Snow;

        public BuildingDress(BuildingRegion region, BuildingStyle style, double area, bool shops, int seed)
        {
            var random = new Random(seed);
            // every number is drawn, used or not, so one choice's odds can change without moving the rest
            double a = random.NextDouble(), b = random.NextDouble(), c = random.NextDouble(), d = random.NextDouble(),
                e = random.NextDouble(), f = random.NextDouble();
            Coat Of(Coat[] from, double at) => from[(int)(at * from.Length)];
            Seed = seed;
            Base = Of(Stones, b);
            Snow = 0.35 + 0.1 * f;
            Bay = 2.9 + 0.5 * e;
            bool big = area > 250, vail = region == BuildingRegion.Vail, breck = region == BuildingRegion.Breckenridge;
            bool grey = vail && c < 0.4 && style == BuildingStyle.Village;
            Timber = grey ? GreyTimber : DarkTimber;
            Eaves = 0.9;
            Chimney = d < 0.65;
            switch (style)
            {
                case BuildingStyle.Mountain:
                    Wall = Of(LodgeWalls, a);
                    Gable = Boards("#7d5b3e");
                    Timber = HoneyTimber;
                    OwnFloor = big;
                    (Ground, Upper) = big ? (FacadeKind.Shop, FacadeKind.WindowWall) : (FacadeKind.Cabin, FacadeKind.Cabin);
                    Paint = 6;
                    (Balconies, Truss, Dormers, Chimney) = (big, true, big, area > 90);
                    Eaves = 1.2;
                    if (big) Bay += 1.2;
                    break;
                case BuildingStyle.Village when vail:
                    Wall = Of(VailStucco, a);
                    Gable = Boards("#77593f");
                    OwnFloor = true;
                    Ground = shops ? FacadeKind.Shop : FacadeKind.Casement;
                    Upper = c < 0.4 ? FacadeKind.Shuttered : FacadeKind.Casement;
                    Paint = Upper != FacadeKind.Shuttered ? 0 : e < 0.55 ? 1 : 2;
                    Corners = Upper == FacadeKind.Casement && d < 0.6 ? Corners.Quoins : Corners.None;
                    (Balconies, Truss, Dormers) = (true, true, true);
                    Eaves = 1.2;
                    break;
                case BuildingStyle.Village when breck:
                    Wall = Of(BreckBoards, a);
                    Gable = Wall.Times(0.9);
                    OwnFloor = big && c < 0.45;
                    Ground = shops ? FacadeKind.Shop : FacadeKind.DoubleHung;
                    Upper = FacadeKind.DoubleHung;
                    Paint = d < 0.55 ? 3 : d < 0.8 ? 4 : 5;
                    Corners = Corners.Boards;
                    (Balconies, Dormers) = (big && e < 0.6, true);
                    Eaves = 0.8;
                    Bay -= 0.5;
                    break;
                case BuildingStyle.Village:
                    Wall = Of(MixedWalls, a);
                    Gable = Boards("#7a6450");
                    OwnFloor = big;
                    (Ground, Upper) = (shops ? FacadeKind.Shop : FacadeKind.Casement, FacadeKind.Casement);
                    Paint = c < 0.5 ? 0 : 7;
                    (Balconies, Dormers) = (e < 0.7, true);
                    break;
                case BuildingStyle.Residential when breck:
                    bool logs = area < 260 && c < 0.3;
                    Wall = logs ? Of(Cabins, a * 0.49) : Of(BreckBoards, a);
                    Gable = logs ? Boards("#70533b") : Wall.Times(0.9);
                    Ground = Upper = FacadeKind.DoubleHung;
                    Paint = logs ? 6 : d < 0.65 ? 3 : d < 0.82 ? 4 : 5;
                    Corners = logs ? Corners.None : Corners.Boards;
                    (Balconies, Eaves) = (e < 0.25, 0.7);
                    break;
                case BuildingStyle.Residential:
                    Wall = vail ? Of(VailHomes, a) : Of(MixedWalls, a);
                    Gable = Boards("#75583f");
                    OwnFloor = area > 200 && c < 0.5;
                    Ground = Upper = FacadeKind.Casement;
                    Paint = d < 0.5 ? 0 : 7;
                    (Balconies, Truss) = (e < 0.6, vail && e < 0.5);
                    break;
                case BuildingStyle.Hut:
                    Wall = Of(Cabins, a);
                    Gable = Wall;
                    Ground = Upper = FacadeKind.Cabin;
                    (Paint, Eaves, Chimney) = (6, 0.45, false);
                    break;
                default:
                    Wall = Of(Sheds, a);
                    Gable = Wall;
                    Timber = Coat.Of(Surface.Enamel, "#6d6a64");
                    Ground = Upper = FacadeKind.Cabin;
                    (Paint, Eaves, Chimney, Bay) = (8, 0.4, false, 6);
                    break;
            }
            Floor = OwnFloor ? Base : Wall;
            Railing = Boards(region == BuildingRegion.Breckenridge && Paint == 4 ? "#7c382c" : style == BuildingStyle.Mountain ? "#84592f"
                : grey ? "#77716a" : "#77593f").Clear();
            Soffit = Boards(style == BuildingStyle.Utility ? "#77746d" : "#7a5d44").Clear();
        }

        /// <summary>the way of building of the pack with this slug</summary>
        public static BuildingRegion RegionOf(string slug) =>
            slug == "vail" ? BuildingRegion.Vail : slug == "breckenridge" ? BuildingRegion.Breckenridge : BuildingRegion.Mixed;

        /// <summary>a building's own number from where it stands (pack metres), to the half metre</summary>
        public static int SeedAt(double x, double y)
        {
            unchecked
            {
                uint h = (uint)(int)Math.Round(x * 2) * 0x9E3779B1u ^ (uint)(int)Math.Round(y * 2) * 0x85EBCA77u;
                h = (h ^ h >> 15) * 0xC2B2AE3Du;
                return (int)((h ^ h >> 13) & 0x7FFFFFFF);
            }
        }
    }
}
