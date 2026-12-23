namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The hint bar's words (TS HintBar.ts, PadGlyphs.ts): the pad's button glyphs and each hint's chip.</summary>
    public static partial class MenuNav
    {
        /// <summary>TS padButtonName / padGlyph as text: PlayStation shapes on a DualSense, else letters</summary>
        public static string PadGlyph(string kind, int b)
        {
            if (kind == "ps")
                switch (b)
                {
                    case 0: return "✕"; case 1: return "○"; case 2: return "□"; case 3: return "△";
                    case 4: return "L1"; case 5: return "R1"; case 6: return "L2"; case 7: return "R2"; case 8: return "Create"; case 9: return "Options"; case 16: return "PS"; case 17: return "Touchpad";
                }
            else
                switch (b)
                {
                    case 0: return "A"; case 1: return "B"; case 2: return "X"; case 3: return "Y";
                    case 4: return "LB"; case 5: return "RB"; case 6: return "LT"; case 7: return "RT"; case 8: return kind == "xbox" ? "View" : "Select"; case 9: return kind == "xbox" ? "Menu" : "Start"; case 16: return kind == "xbox" ? "Guide" : "Home"; case 17: return "Touchpad";
                }
            switch (b) { case 10: return "L3"; case 11: return "R3"; case 12: return "D-pad ↑"; case 13: return "D-pad ↓"; case 14: return "D-pad ←"; case 15: return "D-pad →"; }
            return "";
        }

        /// <summary>a hint's keyboard chip (TS MenuKeys), or "" for a hint with no key</summary>
        public static string KeyChip(string i)
        {
            switch (i)
            {
                case "move": return "↑↓";
                case "adjust": return "←→";
                case "cat": return "Q E";
                case "select": return "Enter / Space";
                case "back": return "Esc";
                case "peek": return "V";
                case "reset": return "R";
                case "putback": return "Del";
                case "discipline": return "B";
                case "wheel": return "←→ ↑↓";
                case "tab": return "Tab";
                default: return "";
            }
        }

        /// <summary>a hint's pad chip in the glyphs of pad kind `k`, or "" for a hint with no button</summary>
        public static string PadChip(string k, string i)
        {
            switch (i)
            {
                case "move": return PadGlyph(k, 12) + " " + PadGlyph(k, 13);
                case "adjust": return PadGlyph(k, 14) + " " + PadGlyph(k, 15);
                case "cat": return PadGlyph(k, 4) + " " + PadGlyph(k, 5);
                case "select": return PadGlyph(k, 0);
                case "back": return PadGlyph(k, 1);
                case "peek": return PadGlyph(k, 3);
                case "reset": case "discipline": return PadGlyph(k, 2);
                case "putback": return PadGlyph(k, 11);
                case "wheel": return "Left stick";
                case "bright": return PadGlyph(k, 6) + " " + PadGlyph(k, 7);
                default: return "";
            }
        }
    }
}
