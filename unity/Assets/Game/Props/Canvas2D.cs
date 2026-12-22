using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: the slice of the HTML canvas the TS props paint their textures with (fillRect, strokeRect, a filled path,
    /// fillText with a horizontal squeeze), so the TS painters port line for line. Pixels are y down as on a canvas.
    /// Shapes are filled on the CPU; text is drawn on the GPU from an OS font (Font.CreateDynamicFontFromOSFont, so
    /// Arial Black or Georgia when the machine has them, the built-in font if not) as glyph quads over the shapes, then
    /// read back into a mipmapped texture. Like three's CanvasTexture (flipY), uv v = 1 is the canvas's top row.
    /// </summary>
    public sealed class Canvas2D
    {
        public readonly int W, H;
        readonly Color32[] px;
        readonly List<(Font font, int size, FontStyle style, string s, float x, float y, float sx, Color32 c)> texts = new List<(Font, int, FontStyle, string, float, float, float, Color32)>();
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        public Canvas2D(int w, int h) { W = w; H = h; px = new Color32[w * h]; }

        public static Color32 Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        /// <summary>the first of `families` the OS has (a CSS font list), else the built-in font</summary>
        public static Font Family(params string[] families)
        {
            string key = string.Join(",", families);
            if (fonts.TryGetValue(key, out var f) && f != null) return f;
            var have = new HashSet<string>(Font.GetOSInstalledFontNames());
            var pick = Array.Find(families, have.Contains);
            f = pick != null ? Font.CreateDynamicFontFromOSFont(pick, 64) : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return fonts[key] = f;
        }

        public void FillRect(float x, float y, float w, float h, Color32 c)
        {
            int x0 = Mathf.Clamp(Mathf.RoundToInt(x), 0, W), x1 = Mathf.Clamp(Mathf.RoundToInt(x + w), 0, W);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(y), 0, H), y1 = Mathf.Clamp(Mathf.RoundToInt(y + h), 0, H);
            for (int j = y0; j < y1; j++)
                for (int i = x0; i < x1; i++) px[j * W + i] = c;
        }

        /// <summary>canvas strokeRect: the line centred on the rectangle's edges</summary>
        public void StrokeRect(float x, float y, float w, float h, float line, Color32 c)
        {
            float l = line / 2;
            FillRect(x - l, y - l, w + line, line, c);
            FillRect(x - l, y + h - l, w + line, line, c);
            FillRect(x - l, y - l, line, h + line, c);
            FillRect(x + w - l, y - l, line, h + line, c);
        }

        /// <summary>fill a closed path (non-zero, sampled at pixel centres)</summary>
        public void FillPath(Color32 c, params Vector2[] p)
        {
            float x0 = W, x1 = 0, y0 = H, y1 = 0; // only the path's own box: an atlas is mostly elsewhere
            foreach (var v in p) { x0 = Math.Min(x0, v.x); x1 = Math.Max(x1, v.x); y0 = Math.Min(y0, v.y); y1 = Math.Max(y1, v.y); }
            int iEnd = Math.Min(W, Mathf.CeilToInt(x1)), jEnd = Math.Min(H, Mathf.CeilToInt(y1));
            for (int j = Math.Max(0, Mathf.FloorToInt(y0)); j < jEnd; j++)
            {
                float y = j + 0.5f;
                for (int i = Math.Max(0, Mathf.FloorToInt(x0)); i < iEnd; i++)
                {
                    float x = i + 0.5f;
                    int wind = 0;
                    for (int k = 0, m = p.Length - 1; k < p.Length; m = k++)
                    {
                        var a = p[m]; var b = p[k];
                        if ((a.y <= y) == (b.y <= y)) continue;
                        float cross = (b.x - a.x) * (y - a.y) - (x - a.x) * (b.y - a.y);
                        if (b.y > a.y && cross > 0) wind++;
                        else if (b.y < a.y && cross < 0) wind--;
                    }
                    if (wind != 0) px[j * W + i] = c;
                }
            }
        }

        /// <summary>
        /// the OS's own bold or italic face ("Arial Bold") drawn plain, when it has one: Unity's style switch on the base
        /// face measured bold text at the regular advances, so it overran its room
        /// </summary>
        static (Font, FontStyle) Face(Font f, FontStyle st)
        {
            if (st == FontStyle.Normal) return (f, st);
            string face = f.name + (st == FontStyle.Bold ? " Bold" : st == FontStyle.Italic ? " Italic" : " Bold Italic");
            if (!fonts.TryGetValue(face, out var g))
                fonts[face] = g = Array.IndexOf(Font.GetOSInstalledFontNames(), face) >= 0 ? Font.CreateDynamicFontFromOSFont(face, 64) : null;
            return g != null ? (g, FontStyle.Normal) : (f, st);
        }

        static CharacterInfo Glyph(Font f, char ch, int size, FontStyle st)
        {
            if (!f.GetCharacterInfo(ch, out var ci, size, st)) { f.RequestCharactersInTexture(ch.ToString(), size, st); f.GetCharacterInfo(ch, out ci, size, st); }
            return ci;
        }

        /// <summary>canvas measureText(s).width</summary>
        public static float Measure(Font f, int size, FontStyle st, string s)
        {
            (f, st) = Face(f, st);
            f.RequestCharactersInTexture(s, size, st);
            float w = 0;
            foreach (char ch in s) w += Glyph(f, ch, size, st).advance;
            return w;
        }

        /// <summary>the cap height (H's top above the baseline) at `size`: measureText('H').actualBoundingBoxAscent</summary>
        public static float CapHeight(Font f, int size, FontStyle st) { (f, st) = Face(f, st); f.RequestCharactersInTexture("H", size, st); return Glyph(f, 'H', size, st).maxY; }

        /// <summary>the size whose capitals stand `capH` pixels tall (TS Landmarks capFont)</summary>
        public static int CapSize(Font f, float capH, FontStyle st)
        {
            float a = CapHeight(f, 100, st);
            return Mathf.Max(1, Mathf.RoundToInt(capH * 100 / (a > 0 ? a : 70)));
        }

        /// <summary>
        /// fillText at (x, y) with the alignment ("left", "center", "right") and baseline ("alphabetic", "middle": the caps
        /// centred on y), squeezed by `sx` about the anchor as a canvas scale(sx, 1) does
        /// </summary>
        public void Text(Font f, int size, FontStyle st, string s, float x, float y, Color32 c, string align = "left", string baseline = "alphabetic", float sx = 1)
        {
            float w = Measure(f, size, st, s) * sx;
            float left = align == "center" ? x - w / 2 : align == "right" ? x - w : x;
            float b = baseline == "middle" ? y + CapHeight(f, size, st) / 2 : y;
            (f, st) = Face(f, st);
            texts.Add((f, size, st, s, left, b, sx, c));
        }

        /// <summary>the finished texture: shapes, then text over them on the GPU, mipmapped and no longer CPU readable</summary>
        public Texture2D ToTexture(string name, int aniso)
        {
            var flipped = new Color32[px.Length];
            for (int j = 0; j < H; j++) Array.Copy(px, j * W, flipped, (H - 1 - j) * W, W);
            var src = new Texture2D(W, H, TextureFormat.RGBA32, false, false);
            src.SetPixels32(flipped); src.Apply();
            var rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            // every glyph is asked for before any is drawn: a request can rebuild the font texture and move the others
            foreach (var t in texts) t.font.RequestCharactersInTexture(t.s, t.size, t.style);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, W, H, 0);
            foreach (var t in texts)
            {
                t.font.material.SetPass(0);
                GL.Begin(GL.QUADS);
                GL.Color(QualitySettings.activeColorSpace == ColorSpace.Linear ? ((Color)t.c).linear : (Color)t.c); // GL colours are written as they are, the RT is sRGB
                float x = t.x;
                foreach (char ch in t.s)
                {
                    t.font.GetCharacterInfo(ch, out var ci, t.size, t.style);
                    float x0 = x + ci.minX * t.sx, x1 = x + ci.maxX * t.sx, y0 = t.y - ci.maxY, y1 = t.y - ci.minY;
                    GL.TexCoord(ci.uvTopLeft); GL.Vertex3(x0, y0, 0);
                    GL.TexCoord(ci.uvTopRight); GL.Vertex3(x1, y0, 0);
                    GL.TexCoord(ci.uvBottomRight); GL.Vertex3(x1, y1, 0);
                    GL.TexCoord(ci.uvBottomLeft); GL.Vertex3(x0, y1, 0);
                    x += ci.advance * t.sx;
                }
                GL.End();
            }
            GL.PopMatrix();
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true, false) { name = name, anisoLevel = aniso, wrapMode = TextureWrapMode.Clamp };
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply(true, true);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(src);
            return tex;
        }
    }
}
