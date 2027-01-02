using System;
using System.Collections.Generic;
using System.Globalization;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>What the rider wears on the head; the goggles stay on the face with every one</summary>
    public enum HeadPiece { Helmet, Beanie, Hood, Bare }

    /// <summary>What the rider wears on the hands</summary>
    public enum HandPiece { Gloves, Mitts }

    /// <summary>Over the face, under the goggles, on the modelled body: nothing, or a balaclava in one of its colours</summary>
    public enum FacePiece { Bare, Black, Rainbow, Custom }

    /// <summary>The jacket's fit: a shell, a puffy, a hoodie (hem lower, a hood on the back), a tall tee (long past the hips)</summary>
    public enum TopFit { Shell, Puffy, Hoodie, TallTee }

    /// <summary>The pants' fit</summary>
    public enum BottomFit { Shell, Baggy, Slim }

    /// <summary>
    /// The board's design (tools/gear_art): Plain takes the Board colour, the rest have their own (<see cref="BoardShape"/>),
    /// which also says what each is built for
    /// </summary>
    public enum BoardArt { Plain, MountainRepair, RetroStripes, NightMoon, TealLeaves, Mini, TwinSuns, Ridgeline }

    /// <summary>The boots: the outfit's own, or strapless ones with a dial, which bring the bindings they step into</summary>
    public enum BootPick { Standard, Strapless }

    /// <summary>
    /// The rider's body: Original is the rig built in code (RiderRigClothes.cs), the cheapest; V4 is the textured Blender model
    /// (Model/Rider_v4.fbx, RiderRigModel.cs). A new round of the model replaces it: its value, its file and its texture set.
    /// The rest are the gear room's people (<see cref="RiderPeople"/>), who have V4's body and heads of their own.
    /// </summary>
    public enum RiderModel { Original, V4, Local, Friend, Mate }

    public static class RiderModelKinds
    {
        /// <summary>one of the gear room's people, not a plain body</summary>
        public static bool IsPerson(this RiderModel model) => model > RiderModel.V4;
    }

    /// <summary>
    /// What a body can wear, each list in the order the settings show it, its first entry the one the rig falls back to.
    /// Original builds every piece and fit in code; a modelled body has one fit (a shell jacket over wide pants) and only
    /// the head and hand variants its file carries (RiderRigModel swaps them in), which <see cref="ModelVariants"/> reads.
    /// </summary>
    public sealed class RiderPieces
    {
        public const TopFit ModelTop = TopFit.Shell;
        public const BottomFit ModelBottom = BottomFit.Baggy;

        /// <summary>whether a modelled body's file has its beanie and its mitts; none until the Unity side reads the files</summary>
        public static Func<RiderModel, (bool beanie, bool mitts)> ModelVariants = _ => (false, false);

        public IReadOnlyList<HeadPiece> Heads { get; }
        public IReadOnlyList<HandPiece> Hands { get; }
        public IReadOnlyList<TopFit> Tops { get; }
        public IReadOnlyList<BottomFit> Bottoms { get; }

        RiderPieces(HeadPiece[] heads, HandPiece[] hands, TopFit[] tops, BottomFit[] bottoms)
        {
            Heads = heads; Hands = hands; Tops = tops; Bottoms = bottoms;
        }

        public static RiderPieces Of(RiderModel model)
        {
            if (model == RiderModel.Original)
                return new RiderPieces(new[] { HeadPiece.Helmet, HeadPiece.Beanie, HeadPiece.Hood, HeadPiece.Bare },
                    new[] { HandPiece.Gloves, HandPiece.Mitts }, new[] { TopFit.Shell, TopFit.Puffy, TopFit.Hoodie, TopFit.TallTee },
                    new[] { BottomFit.Baggy, BottomFit.Shell, BottomFit.Slim });
            var (beanie, mitts) = ModelVariants(model);
            return new RiderPieces(beanie ? new[] { HeadPiece.Helmet, HeadPiece.Beanie } : new[] { HeadPiece.Helmet },
                mitts ? new[] { HandPiece.Gloves, HandPiece.Mitts } : new[] { HandPiece.Gloves },
                new[] { ModelTop }, new[] { ModelBottom });
        }
    }

    /// <summary>
    /// A fit as the rig builds it (FEAT-596): a scale per region on the ring radii, and how far the hem hangs. The torso
    /// and arm scales are the top's, the thigh, knee, shin and cuff scales the bottom's; the knee and elbow rings are
    /// scaled less so a bent joint does not poke through.
    /// </summary>
    public readonly struct FitShape
    {
        public readonly float Torso, Arm, Elbow, HemDrop, HemFlare, Thigh, Knee, Shin, Cuff;
        /// <summary>a hood bump on the back of the neck; a ring stacked over the boot and a dropped crotch (baggy)</summary>
        public readonly bool Hood, BootRing, DropCrotch;

        FitShape(float torso, float arm, float elbow, float hemDrop, float hemFlare, bool hood,
            float thigh, float knee, float shin, float cuff, bool bootRing)
        {
            Torso = torso; Arm = arm; Elbow = elbow; HemDrop = hemDrop; HemFlare = hemFlare; Hood = hood;
            Thigh = thigh; Knee = knee; Shin = shin; Cuff = cuff; BootRing = DropCrotch = bootRing;
        }

        /// <summary>the fit table (taste values; RiderView's deck clearance adds the shin's and thigh's extra radius)</summary>
        public static FitShape Of(TopFit top, BottomFit bottom)
        {
            var (t, a, e, h, f, hood) = top switch
            {
                TopFit.Puffy => (1.25f, 1.25f, 1.15f, 0f, 1f, false),
                TopFit.Hoodie => (1.08f, 1.05f, 1.05f, 0.08f, 1f, true),
                TopFit.TallTee => (1.1f, 1f, 1f, 0.25f, 1.15f, false),
                _ => (1f, 1f, 1f, 0f, 1f, false),
            };
            var (th, k, sh, c, boot) = bottom switch
            {
                BottomFit.Baggy => (1.2f, 1.12f, 1.3f, 1.35f, true),
                BottomFit.Slim => (0.85f, 0.85f, 0.85f, 0.85f, false),
                _ => (1f, 1f, 1f, 1f, false),
            };
            return new FitShape(t, a, e, h, f, hood, th, k, sh, c, boot);
        }
    }

    /// <summary>
    /// The rider's look: the pieces the rig builds (the outfit's colours are the materials'). Read from the outfit setting,
    /// whose strings are the members' lowercase names; a value this build has no piece for gives the default. The rig is
    /// rebuilt only when the look changes, so it compares by value. Plain C#, so the dotnet tests read it.
    /// </summary>
    public sealed class RiderLook : IEquatable<RiderLook>
    {
        public HeadPiece Head { get; }
        public HandPiece Hands { get; }
        public TopFit Top { get; }
        public BottomFit Bottom { get; }
        /// <summary>the pants in the jacket's material and colour (a race suit, an 80s one-piece)</summary>
        public bool OnePiece { get; }
        /// <summary>the body the rig is built from</summary>
        public RiderModel Model { get; }
        /// <summary>the balaclava; always bare on Original and on a person, who have none</summary>
        public FacePiece Face { get; }
        public BoardArt Board { get; }
        public BootPick Boots { get; }
        /// <summary>
        /// what the face's material is tinted (0xRRGGBB), null for the rider's own skin. A tint alone never rebuilds the rig, so
        /// the look is equal without it. The rainbow has its colours in the texture: its tint is the far body's, one flat colour
        /// </summary>
        public int? FaceTint { get; }

        /// <summary>
        /// the default rider: the modelled body in helmet and gloves. Its one fit is the shell top over baggy pants that is also
        /// Original's default (TS's rider is a shell over shell pants)
        /// </summary>
        public static readonly RiderLook Default = new RiderLook(HeadPiece.Helmet, HandPiece.Gloves);

        public RiderLook(HeadPiece head, HandPiece hands, TopFit top = TopFit.Shell, BottomFit bottom = BottomFit.Baggy, bool onePiece = false,
            RiderModel model = RiderModel.V4, FacePiece face = FacePiece.Bare, int faceColour = DefaultFaceColour,
            BoardArt board = BoardArt.Plain, BootPick boots = BootPick.Standard)
        {
            Board = board;
            Boots = boots;
            Model = model;
            Face = model == RiderModel.V4 ? face : FacePiece.Bare;
            FaceTint = Face switch
            {
                FacePiece.Black => 0x101114,
                FacePiece.Rainbow => 0xb04a6e,
                FacePiece.Custom => faceColour,
                _ => (int?)null,
            };
            this.face = face;
            this.faceColour = faceColour;
            Head = head;
            Hands = hands;
            Top = top;
            Bottom = bottom;
            OnePiece = onePiece;
        }

        /// <summary>the picks as they were made, kept for <see cref="WithModel"/></summary>
        readonly FacePiece face;
        readonly int faceColour;
        /// <summary>a custom balaclava's colour until the player picks one</summary>
        const int DefaultFaceColour = 0xef4444;

        /// <summary>
        /// the fit's shape for the rig; a modelled body has one fit, a shell jacket over wide pants, which the deck clearance
        /// reads as the baggy fit
        /// </summary>
        public FitShape Fit => Model == RiderModel.Original ? FitShape.Of(Top, Bottom) : FitShape.Of(RiderPieces.ModelTop, RiderPieces.ModelBottom);

        /// <summary>
        /// the look in the outfit setting (`head`, `hands`, `top`, `bottom`, `onePiece`, `model`, `face`, `faceColor`, `boardArt`,
        /// `boots`); null, or a key missing or unknown, gives the default's. A save with an earlier round of the model (v1 to v3) rides as the one there is.
        /// </summary>
        public static RiderLook FromOutfit(Outfit outfit) =>
            new RiderLook(Parse(outfit, "head", Default.Head), Parse(outfit, "hands", Default.Hands), Parse(outfit, "top", Default.Top),
                Parse(outfit, "bottom", Default.Bottom), outfit?["onePiece"] is bool one ? one : Default.OnePiece,
                Array.IndexOf(Retired, outfit?.Str("model")) >= 0 ? RiderModel.V4
                    : Parse(outfit, "model", Default.Model),
                Parse(outfit, "face", FacePiece.Bare), Rgb(outfit, "faceColor", DefaultFaceColour),
                BoardOf(outfit), Parse(outfit, "boots", BootPick.Standard));

        /// <summary>the board in an outfit setting; the mini one only hangs in the gear room, so nobody rides it</summary>
        public static BoardArt BoardOf(Outfit outfit)
        {
            var art = Parse(outfit, "boardArt", BoardArt.Plain);
            return art == BoardArt.Mini ? BoardArt.Plain : art;
        }

        /// <summary>the setting strings of the model's earlier rounds, no longer in the game</summary>
        static readonly string[] Retired = { "v1", "v2", "v3" };

        /// <summary>this look with another body</summary>
        public RiderLook WithModel(RiderModel model) => new RiderLook(Head, Hands, Top, Bottom, OnePiece, model, face, faceColour, Board, Boots);

        /// <summary>an enum from a setting string by member name only: never a number string ("1"), never an unknown name</summary>
        static T Parse<T>(Outfit o, string key, T fallback) where T : struct, Enum =>
            o?.Str(key) is string s
            && Array.Exists(Enum.GetNames(typeof(T)), n => string.Equals(n, s, StringComparison.OrdinalIgnoreCase))
            && Enum.TryParse(s, true, out T e) ? e : fallback;

        /// <summary>a colour from a "#rrggbb" setting string</summary>
        static int Rgb(Outfit o, string key, int fallback) =>
            o?.Str(key) is string s && s.Length == 7 && s[0] == '#'
            && int.TryParse(s.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb) ? rgb : fallback;

        /// <summary>the setting string for a piece</summary>
        public static string Key<T>(T piece) where T : struct, Enum
        {
            string n = piece.ToString();
            return char.ToLowerInvariant(n[0]) + n.Substring(1);
        }

        public bool Equals(RiderLook o) =>
            o != null && Head == o.Head && Hands == o.Hands && Top == o.Top && Bottom == o.Bottom && OnePiece == o.OnePiece && Model == o.Model
            && Face == o.Face && Board == o.Board && Boots == o.Boots;
        public override bool Equals(object o) => Equals(o as RiderLook);
        public override int GetHashCode() => (int)Head | (int)Hands << 4 | (int)Top << 8 | (int)Bottom << 12 | (OnePiece ? 1 << 16 : 0) | (int)Model << 20
            | (int)Face << 24 | (int)Board << 26 | (int)Boots << 30;
        public override string ToString() => $"{Head} {Hands} {Top} {Bottom}{(OnePiece ? " one-piece" : "")}{(Model != RiderModel.Original ? " " + Model : "")}"
            + (Face != FacePiece.Bare ? $" {Face} balaclava" : "")
            + (Board != BoardArt.Plain ? $" {Board} board" : "") + (Boots != BootPick.Standard ? $" {Boots} boots" : "");
    }
}
