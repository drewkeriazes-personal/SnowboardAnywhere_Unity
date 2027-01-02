using System.Collections.Generic;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>a board from the side with no weight on it: arched, arched with its ends lifted early, or well before them, or only its nose</summary>
    public enum BoardProfile { Camber, CamberEarlyRise, CamberRockerNose, CamberRockerTips }

    /// <summary>a board from above: the same both ways, or so but for a slightly longer nose, or with a nose of its own</summary>
    public enum BoardOutline { TrueTwin, DirectionalTwin, Directional }

    /// <summary>
    /// A board's sizes, as its maker prints them where one does (docs/research/board-types.md): what its card in the gear room
    /// shows, and what tools/gear_art/outline.py cuts its mesh to, whose check() holds the two together. Plain C#.
    /// </summary>
    public readonly struct BoardPlan
    {
        static readonly Dictionary<BoardArt, BoardPlan> Plans = new Dictionary<BoardArt, BoardPlan>
        {
            // length, nose, waist and tail widths, the tips' lengths, how far behind the middle he stands (mm), sidecut (m), flex
            [BoardArt.Plain] = new BoardPlan(1560, 297, 253, 290, 215, 200, 0, 7.8f, 5, 5, BoardProfile.Camber, BoardOutline.Directional,
                true),
            [BoardArt.MountainRepair] = new BoardPlan(1580, 305, 262, 305, 215, 200, 20, 7.9f, 4, 7, BoardProfile.Camber,
                BoardOutline.Directional),
            [BoardArt.RetroStripes] = new BoardPlan(1550, 300, 252, 290, 250, 170, 65, 7.5f, 7, 7, BoardProfile.CamberRockerNose,
                BoardOutline.Directional),
            [BoardArt.NightMoon] = new BoardPlan(1580, 295, 251, 295, 205, 205, 0, 7.7f, 3, 5, BoardProfile.CamberEarlyRise,
                BoardOutline.TrueTwin),
            [BoardArt.TwinSuns] = new BoardPlan(1580, 300, 254, 300, 185, 185, 0, 8.1f, 5, 5, BoardProfile.CamberEarlyRise,
                BoardOutline.TrueTwin),
            [BoardArt.Ridgeline] = new BoardPlan(1590, 304, 261, 304, 219, 199, 10, 8f, 4, 6, BoardProfile.CamberRockerTips,
                BoardOutline.DirectionalTwin),
            [BoardArt.TealLeaves] = new BoardPlan(1480, 283, 240, 283, 200, 190, 0, 7.8f, 5, 5, BoardProfile.Camber,
                BoardOutline.Directional, true),
            [BoardArt.Mini] = new BoardPlan(900, 205, 183, 205, 170, 170, 0, 7.8f, 5, 5, BoardProfile.Camber, BoardOutline.TrueTwin, true),
        };

        /// <summary>mm: tip to tip, and across where the nose begins, at the waist and where the tail begins</summary>
        public float Length { get; }
        public float Nose { get; }
        public float Waist { get; }
        public float Tail { get; }
        /// <summary>mm, how long the turned up ends are</summary>
        public float NoseTip { get; }
        public float TailTip { get; }
        /// <summary>mm, how far behind the board's middle his stance is</summary>
        public float Stance { get; }
        /// <summary>m, its radius</summary>
        public float Sidecut { get; }
        /// <summary>1 soft to 10 stiff, as a range where its maker gives one</summary>
        public int FlexFrom { get; }
        public int FlexTo { get; }
        public BoardProfile Profile { get; }
        public BoardOutline Outline { get; }
        /// <summary>its sizes are ours, from its looks: no real board stands behind them</summary>
        public bool Estimated { get; }

        BoardPlan(float length, float nose, float waist, float tail, float noseTip, float tailTip, float stance, float sidecut,
            int flexFrom, int flexTo, BoardProfile profile, BoardOutline outline, bool estimated = false)
        {
            (Length, Nose, Waist, Tail, NoseTip, TailTip, Stance) = (length, nose, waist, tail, noseTip, tailTip, stance);
            (Sidecut, FlexFrom, FlexTo, Profile, Outline, Estimated) = (sidecut, flexFrom, flexTo, profile, outline, estimated);
        }

        public static BoardPlan Of(BoardArt art) => Plans[art];

        /// <summary>mm of steel that touches the snow on edge</summary>
        public float Edge => Length - NoseTip - TailTip;
        /// <summary>mm, how far the stance is behind the edge's middle, which is how a maker gives it</summary>
        public float SetBack => Stance - (NoseTip - TailTip) / 2;
        /// <summary>the share of his weight on the tail's half of the edge, standing even on both feet</summary>
        public float WeightBack => 0.5f + SetBack / Edge;
    }
}
