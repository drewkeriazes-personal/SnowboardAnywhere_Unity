using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The picture on the screen the local types at: a dark code editor with this game open in it. Files down the left, code
    /// in the middle, its minimap on the right and a terminal below. No product's name or mark is on it.
    /// </summary>
    public sealed partial class GearRoomShell
    {
        static readonly string[] Code =
        {
            "/// <summary>a yeti on his day off</summary>",
            "public sealed class Yeti : IMonster",
            "{",
            "    const float Patience = 12.5f; // m/s",
            "    readonly Mug _mug = new Mug(Beer.Amber);",
            "",
            "    public void Step(Rider rider, float dt)",
            "    {",
            "        if (OffDuty)",
            "        {",
            "            _mug.Sip(dt);",
            "            return;",
            "        }",
            "        if (rider.Speed < Patience)",
            "            Chase(rider, dt);",
            "        else",
            "            Say(\"Respect.\");",
            "    }",
            "}",
        };

        static readonly string[] Words =
            { "public", "sealed", "class", "const", "float", "readonly", "new", "void", "if", "else", "return" };
        static readonly string[] Types = { "Yeti", "IMonster", "Mug", "Beer", "Rider" };

        /// <summary>the line he is on: lit, with the cursor at its end</summary>
        const int AtLine = 14;

        static Texture2D CodeEditor()
        {
            const int w = 1280, h = 720, bar = 52, side = 262, tabs = 40, foot = 26, terminal = 528, map = 1164;
            const int size = 21, line = 24;
            var c = new Canvas2D(w, h);
            Font mono = Canvas2D.Family("Consolas", "Menlo", "Courier New"), ui = Canvas2D.Family("Segoe UI", "Helvetica Neue", "Arial");
            Color32 ground = Canvas2D.Hex("#1e1e1e"), panel = Canvas2D.Hex("#252526"), rail = Canvas2D.Hex("#333333"),
                dim = Canvas2D.Hex("#858585"), ink = Canvas2D.Hex("#d4d4d4"), lit = Canvas2D.Hex("#37373d"), blue = Canvas2D.Hex("#007acc");
            float column = Canvas2D.Measure(mono, size, FontStyle.Normal, "0000000000") / 10;

            c.FillRect(0, 0, w, h, ground);
            c.FillRect(0, 0, bar, h, rail);
            for (int i = 0; i < 5; i++) c.StrokeRect(16, 20 + 50 * i, 20, 22, 2.5f, i == 0 ? Color.white : (Color)dim);
            c.FillRect(0, 12, 3, 38, Color.white);

            c.FillRect(bar, 0, side - bar, h, panel);
            c.Text(ui, 14, FontStyle.Normal, "EXPLORER", bar + 18, 28, dim);
            var files = new (int depth, string name, string colour)[] { (0, "SnowboardAnywhere", "#cccccc"), (1, "Game", "#cccccc"),
                (2, "Monster", "#e2c08d"), (3, "Yeti.cs", "#e2c08d"), (3, "YetiFur.hlsl", "#cccccc"), (2, "Rider", "#cccccc"),
                (3, "Rider.cs", "#cccccc"), (3, "Jumps.cs", "#73c991"), (2, "Snow", "#cccccc"), (2, "Lifts", "#cccccc"),
                (2, "Park", "#cccccc"), (1, "Packs", "#cccccc"), (2, "vail", "#cccccc"), (0, "README.md", "#cccccc") };
            for (int i = 0; i < files.Length; i++)
            {
                float y = 44 + 28 * i;
                if (files[i].name == "Yeti.cs") c.FillRect(bar, y, side - bar, 28, lit);
                c.Text(ui, 17, FontStyle.Normal, files[i].name, bar + 20 + 14 * files[i].depth, y + 20, Canvas2D.Hex(files[i].colour));
            }

            c.FillRect(side, 0, w - side, tabs, panel);
            c.FillRect(side, 0, 130, tabs, ground);
            c.FillRect(side, 0, 130, 2, blue);
            c.Text(ui, 17, FontStyle.Normal, "Yeti.cs", side + 22, 27, Canvas2D.Hex("#e2c08d"));
            c.Text(ui, 17, FontStyle.Normal, "Jumps.cs", side + 154, 27, dim);

            for (int i = 0; i < Code.Length; i++)
            {
                float y = tabs + 12 + line * i, from = side + 62;
                if (i == AtLine) c.FillRect(from - 6, y, map - from, line, Canvas2D.Hex("#2a2d2e"));
                c.Text(mono, 18, FontStyle.Normal, (i + 1).ToString(), side + 42, y + 18, i == AtLine ? ink : dim, "right");
                foreach (var (at, text, colour) in Inked(Code[i]))
                {
                    c.Text(mono, size, FontStyle.Normal, text, from + at * column, y + 18, colour);
                    c.FillRect(map + 8 + at * 1.9f, tabs + 12 + 5 * i, text.Length * 1.9f, 2.5f, Color32.Lerp(ground, colour, 0.7f));
                }
                if (i == AtLine) c.FillRect(from + Code[i].Length * column + 1, y + 2, 2.5f, line - 4, Color.white);
            }

            c.FillRect(side, terminal, w - side, 1.5f, Canvas2D.Hex("#454545"));
            c.Text(ui, 14, FontStyle.Normal, "PROBLEMS      OUTPUT", side + 22, terminal + 26, dim);
            c.Text(ui, 14, FontStyle.Bold, "TERMINAL", side + 196, terminal + 26, Color.white);
            c.Text(mono, 18, FontStyle.Normal, "> dotnet test", side + 22, terminal + 60, ink);
            c.Text(mono, 18, FontStyle.Normal, "Passed!", side + 22, terminal + 86, Canvas2D.Hex("#73c991"));
            c.Text(mono, 18, FontStyle.Normal, "Failed: 0, Yetis: 1", side + 22 + 9 * column, terminal + 86, ink);
            c.Text(mono, 18, FontStyle.Normal, "> one more run", side + 22, terminal + 112, ink);

            c.FillRect(0, h - foot, w, foot, blue);
            c.Text(ui, 15, FontStyle.Normal, "powder-day*", 16, h - 8, Color.white);
            c.Text(ui, 15, FontStyle.Normal, $"Ln {AtLine + 1}, Col {Code[AtLine].Length + 1}      UTF-8      C#", w - 20, h - 8,
                Color.white, "right");
            return c.ToTexture("gear room code editor", 4);
        }

        /// <summary>a line of code word by word, each with the column it starts at and its colour in the editor</summary>
        static IEnumerable<(int At, string Text, Color32 Colour)> Inked(string line)
        {
            for (int i = 0; i < line.Length;)
            {
                if (line[i] == ' ') { i++; continue; }
                int end = i + 1;
                string colour = "#d4d4d4";
                if (line[i] == '/')
                    (end, colour) = (line.Length, "#6a9955");
                else if (line[i] == '"')
                    (end, colour) = (line.IndexOf('"', i + 1) + 1, "#ce9178");
                else if (char.IsDigit(line[i]))
                {
                    while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '.')) end++;
                    colour = "#b5cea8";
                }
                else if (char.IsLetter(line[i]) || line[i] == '_')
                {
                    while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_')) end++;
                    string word = line.Substring(i, end - i);
                    colour = Array.IndexOf(Words, word) >= 0 ? "#569cd6" : Array.IndexOf(Types, word) >= 0 ? "#4ec9b0"
                        : end < line.Length && line[end] == '(' ? "#dcdcaa" : "#9cdcfe";
                }
                yield return (i, line.Substring(i, end - i), Canvas2D.Hex(colour));
                i = end;
            }
        }
    }
}
