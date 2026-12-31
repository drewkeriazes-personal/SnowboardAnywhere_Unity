using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>What one of the other people on the mountain wears: a colour (hex) for each part, and which head and hand piece</summary>
    public sealed class Outfit
    {
        public readonly string Name, Jacket, Pants, Head, Board, Hands;
        public readonly HeadPiece HeadPiece;
        public readonly HandPiece HandPiece;

        public Outfit(string name, string jacket, string pants, string head, string board, string hands,
            HeadPiece headPiece = HeadPiece.Helmet, HandPiece handPiece = HandPiece.Gloves)
        {
            Name = name; Jacket = jacket; Pants = pants; Head = head; Board = board; Hands = hands;
            HeadPiece = headPiece; HandPiece = handPiece;
        }
    }

    /// <summary>
    /// What the other people wear, apart from the player's presets: whole outfits, so nobody's colours clash by chance. Most are a
    /// muted jacket over dark or earth pants and a few are loud, as in a real lift line. They share a few colours: a colour in view
    /// costs a draw, an outfit nothing (<see cref="CrowdView"/>). Engine-free.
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
            new Outfit("Sand and brown", Sand, Brown, Rust, Teal, Brown, Beanie, Mitts),
            new Outfit("Black and khaki", Black, Khaki, White, Blue, Black),
            new Outfit("Rust and charcoal", Rust, Charcoal, Black, White, Black),
            new Outfit("Grey and olive", Grey, Olive, Mustard, Black, Brown, Beanie),
            new Outfit("Lime and black", Lime, Black, Black, White, Black),
            new Outfit("Brown and khaki", Brown, Khaki, Charcoal, Orange, Black, HeadPiece.Helmet, Mitts),
            new Outfit("Slate and black", Slate, Black, White, White, Brown),
            new Outfit("Pink and charcoal", Pink, Charcoal, Black, Teal, Black),
            new Outfit("Charcoal and brown", Charcoal, Brown, Burgundy, Mustard, Brown, Beanie, Mitts),
            new Outfit("Mustard and black", Mustard, Black, Charcoal, Blue, Black),
            new Outfit("Forest and khaki", Forest, Khaki, Black, Orange, Brown),
            // the runs and the lifts
            new Outfit("Navy and black", Navy, Black, Black, Red, Black),
            new Outfit("Black and charcoal", Black, Charcoal, Charcoal, Blue, Black),
            new Outfit("Charcoal and black", Charcoal, Black, White, Black, Brown, HeadPiece.Helmet, Mitts),
            new Outfit("Burgundy and black", Burgundy, Black, Black, White, Black),
            new Outfit("Slate and navy", Slate, Navy, Charcoal, Orange, Brown),
            new Outfit("Red and black", Red, Black, White, Black, Black),
            new Outfit("Forest and black", Forest, Black, Charcoal, Red, Brown),
            new Outfit("Grey and navy", Grey, Navy, Navy, Blue, Black, Beanie, Mitts),
            new Outfit("Teal and charcoal", Teal, Charcoal, White, White, Black),
            new Outfit("Navy and khaki", Navy, Khaki, White, Teal, Brown),
            new Outfit("Orange and charcoal", Orange, Charcoal, Black, Black, Black),
            new Outfit("Sand and black", Sand, Black, Black, Blue, Brown, HeadPiece.Helmet, Mitts),
        };

        /// <summary>
        /// the first this many are the park's: exactly half. A rider in one may turn into a park he passes (Crowd.ComeIn), so the
        /// share is how many do
        /// </summary>
        public const int Park = 12;

        /// <summary>`drawn`, or the next of the first `count` outfits that nobody near wears; with none free, `drawn`</summary>
        public static int Unworn(int drawn, int count, Func<int, bool> worn)
        {
            for (int i = 0; i < count; i++)
                if (!worn((drawn + i) % count)) return (drawn + i) % count;
            return drawn;
        }
    }
}
