using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>a part of a person with a colour of its own: RiderRig's material slots in their order, then two of
    /// its own: the jacket's sleeves, and the bindings and poles</summary>
    public enum PersonPart { Jacket, Pants, Head, Hands, Boots, Board, Skin, Goggles, Sleeves, Gear }

    /// <summary>What one of the other people on the mountain wears: a colour (hex) for each part, and which head and hand piece</summary>
    public sealed class Outfit
    {
        public readonly string Name, Jacket, Pants, Head, Board, Hands, Sleeves;
        /// <summary>the balaclava's colour; null for a bare face</summary>
        public readonly string Balaclava;
        public readonly HeadPiece HeadPiece;
        public readonly HandPiece HandPiece;

        public Outfit(string name, string jacket, string pants, string head, string board, string hands,
            HeadPiece headPiece = HeadPiece.Helmet, HandPiece handPiece = HandPiece.Gloves, string sleeves = null, string balaclava = null)
        {
            Name = name; Jacket = jacket; Pants = pants; Head = head; Board = board; Hands = hands;
            HeadPiece = headPiece; HandPiece = handPiece; Sleeves = sleeves ?? jacket; Balaclava = balaclava;
        }
    }

    /// <summary>
    /// What the other people wear, apart from the player's presets: whole outfits, so nobody's colours clash by chance. Most are a
    /// muted jacket over dark or earth pants, a few are loud and about a third come with a balaclava, as in a real lift line.
    /// Each is worn by <see cref="People"/> kinds of people, who differ in skin, lens and boots. An outfit on a person is a row
    /// of one small texture (<see cref="PeopleBake"/>), so more of them cost no draws. Engine-free.
    /// </summary>
    public static class Wardrobe
    {
        const string Black = "#17191d", Charcoal = "#3a3f47", Grey = "#8c929a", White = "#e6e8ea", Navy = "#1f2f4d", Slate = "#46637f",
            Forest = "#2f5140", Olive = "#5a5b3a", Brown = "#4a3a2c", Khaki = "#8a7a5a", Sand = "#b8a37c", Rust = "#a8502c",
            Burgundy = "#6b2430", Mustard = "#d09a22", Red = "#c4262e", Teal = "#1f8a8c", Lime = "#b7d433", Pink = "#d94f8a",
            Orange = "#e0661f", Blue = "#2a6fb5";

        const HeadPiece Beanie = HeadPiece.Beanie;
        const HandPiece Mitts = HandPiece.Mitts;

        /// <summary>every outfit, those the park's riders wear first</summary>
        public static readonly IReadOnlyList<Outfit> All = new[]
        {
            // the park: earth and washed colours, most of the beanies, three loud ones
            new Outfit("Olive and black", Olive, Black, Black, Orange, Black),
            new Outfit("Sand and brown", Sand, Brown, Rust, Teal, Brown, Beanie, Mitts, sleeves: Brown),
            new Outfit("Black and khaki", Black, Khaki, White, Blue, Black, balaclava: Black),
            new Outfit("Rust and charcoal", Rust, Charcoal, Black, White, Black),
            new Outfit("Grey and olive", Grey, Olive, Mustard, Black, Brown, Beanie, sleeves: Charcoal),
            new Outfit("Lime and black", Lime, Black, Black, White, Black, balaclava: Black),
            new Outfit("Brown and khaki", Brown, Khaki, Charcoal, Orange, Black, HeadPiece.Helmet, Mitts),
            new Outfit("Slate and black", Slate, Black, White, White, Brown, sleeves: Navy),
            new Outfit("Pink and charcoal", Pink, Charcoal, Black, Teal, Black, balaclava: Teal),
            new Outfit("Charcoal and brown", Charcoal, Brown, Burgundy, Mustard, Brown, Beanie, Mitts),
            new Outfit("Mustard and black", Mustard, Black, Charcoal, Blue, Black, sleeves: Black, balaclava: Black),
            new Outfit("Forest and khaki", Forest, Khaki, Black, Orange, Brown),
            // the runs and the lifts
            new Outfit("Navy and black", Navy, Black, Black, Red, Black, balaclava: Black),
            new Outfit("Black and charcoal", Black, Charcoal, Charcoal, Blue, Black),
            new Outfit("Charcoal and black", Charcoal, Black, White, Black, Brown, HeadPiece.Helmet, Mitts, balaclava: Charcoal),
            new Outfit("Burgundy and black", Burgundy, Black, Black, White, Black, sleeves: Charcoal),
            new Outfit("Slate and navy", Slate, Navy, Charcoal, Orange, Brown),
            new Outfit("Red and black", Red, Black, White, Black, Black, sleeves: Black, balaclava: Black),
            new Outfit("Forest and black", Forest, Black, Charcoal, Red, Brown),
            new Outfit("Grey and navy", Grey, Navy, Navy, Blue, Black, Beanie, Mitts),
            new Outfit("Teal and charcoal", Teal, Charcoal, White, White, Black, balaclava: White),
            new Outfit("Navy and khaki", Navy, Khaki, White, Teal, Brown, sleeves: Slate),
            new Outfit("Orange and charcoal", Orange, Charcoal, Black, Black, Black, balaclava: Black),
            new Outfit("Sand and black", Sand, Black, Black, Blue, Brown, HeadPiece.Helmet, Mitts),
        };

        /// <summary>
        /// the first this many are the park's: exactly half. A rider in one may turn into a park he passes (Crowd.ComeIn), so the
        /// share is how many do
        /// </summary>
        public const int Park = 12;

        /// <summary>
        /// `drawn`, or the next outfit that nobody near wears, of the park's for a park's and of the rest for the rest, so the share
        /// that turns into a park stays; with none free, `drawn`
        /// </summary>
        public static int Unworn(int drawn, Func<int, bool> worn)
        {
            int first = drawn < Park ? 0 : Park, count = drawn < Park ? Park : All.Count - Park;
            for (int i = 0; i < count; i++)
            {
                int next = first + (drawn - first + i) % count;
                if (!worn(next)) return next;
            }
            return drawn;
        }

        static readonly string[] Skins = { "#d9b08c", "#8a5a3a", "#f0c8a8", "#5a3b28", "#c08a5e", "#e3b995" };
        static readonly string[] Lenses = { "#ff8a00", "#2a6fd0", "#20242a", "#c8402a", "#c9a227", "#2f8f6a" };
        static readonly string[] Boots = { "#22262e", "#22262e", "#6b7078", "#7a6048", "#22262e", "#d8dade" };

        /// <summary>the kinds of people, and the rows the outfits on all of them take</summary>
        public static int People => Skins.Length;
        public static int Rows => All.Count * People;

        /// <summary>the row of `outfit` on person `who`, any number from 0 that stays theirs</summary>
        public static int Row(int outfit, int who) => who % People * All.Count + outfit;

        public static Outfit Worn(int row) => All[row % All.Count];

        /// <summary>the colour (hex) of `part` in a row</summary>
        public static string Colour(int row, PersonPart part)
        {
            var o = Worn(row);
            int kind = row / All.Count;
            return part switch
            {
                PersonPart.Jacket => o.Jacket,
                PersonPart.Sleeves => o.Sleeves,
                PersonPart.Pants => o.Pants,
                PersonPart.Head => o.Head,
                PersonPart.Hands => o.Hands,
                PersonPart.Board => o.Board,
                PersonPart.Boots => Boots[kind],
                PersonPart.Gear => Boots[0],
                PersonPart.Skin => o.Balaclava ?? Skins[kind],
                PersonPart.Goggles => Lenses[kind],
                _ => throw new ArgumentOutOfRangeException(nameof(part)),
            };
        }

        /// <summary>how smooth `part` is, 0 to 1: a lens and a shell catch the sun, cloth and wool do not</summary>
        public static double Gloss(int row, PersonPart part) => part switch
        {
            PersonPart.Goggles => 0.8,
            PersonPart.Board => 0.6,
            PersonPart.Head => Worn(row).HeadPiece == HeadPiece.Helmet ? 0.5 : 0.1,
            PersonPart.Boots => 0.3,
            PersonPart.Skin when Worn(row).Balaclava != null => 0.1,
            _ => 0.2,
        };

        /// <summary>how tall person `who` is against the player's rider; those made one after the other are never close</summary>
        public static double Height(int who) => 0.93 + 0.12 * (who * 0.618034 % 1);
    }
}
