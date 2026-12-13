using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Lens;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The first person goggles over the ride (TS #lens canvas and #goggles frame): the frost, the drifting spray and the
    /// landing's darkening on the lens, and over them the frame, its tint in the worn lens's colour, and the outline and
    /// glare. <see cref="GoggleFx"/> runs them; <see cref="GoggleArt"/>'s masks are the pictures. Under the HUD's text.
    /// </summary>
    public sealed class GoggleOverlay
    {
        /// <summary>the frame's square mask, stretched over the HUD as the TS SVG is</summary>
        const int FrameSize = 1024;
        /// <summary>the soft dot the flakes are drawn with (px)</summary>
        const int DotSize = 32;
        /// <summary>the frost's colour (TS's haze is 235, 245, 255 and its crystals white)</summary>
        static readonly Color FrostColour = new Color32(242, 249, 255, 255);

        public readonly VisualElement el = Layer("goggles");
        public readonly GoggleFx fx;
        readonly VisualElement _frost = Layer(), _flakes = Layer(), _dark = Layer();
        readonly VisualElement _frame = Layer(), _frameDark = Layer(), _tint = Layer(), _light = Layer();
        readonly List<VisualElement> _flakeEls = new List<VisualElement>();
        readonly System.Random _random = new System.Random();
        Texture2D _frostTex, _dotTex;
        /// <summary>the frame's masks, rasterised off the main thread at start (about 0.1 s of work)</summary>
        readonly System.Threading.Tasks.Task<GoggleArt.Frame> _art = System.Threading.Tasks.Task.Run(() => GoggleArt.BuildFrame(FrameSize));
        bool _frameBuilt;
        Vector2Int _frostSize;
        int _lens = -1;

        public GoggleOverlay()
        {
            fx = new GoggleFx(_random.NextDouble);
            _dark.style.backgroundColor = Color.black;
            _frost.style.unityBackgroundImageTintColor = FrostColour;
            foreach (var e in new[] { _frost, _flakes, _dark, _frame }) el.Add(e);
            foreach (var e in new[] { _frameDark, _tint, _light }) _frame.Add(e);
            _frameDark.style.unityBackgroundImageTintColor = Color.black;
            Hide();
        }

        static VisualElement Layer(string name = null)
        {
            var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.left = 0; e.style.top = 0; e.style.right = 0; e.style.bottom = 0;
            return e;
        }

        /// <summary>
        /// One frame: <paramref name="firstPerson"/> the first person camera, <paramref name="show"/> and FP goggles on,
        /// <paramref name="lensSwatch"/> the worn lens's colour (0xRRGGBB), or null for no lens and no tint
        /// </summary>
        public void Frame(GoggleRider r, double dt, bool firstPerson, bool show, bool onLift, double strength, int? lensSwatch)
        {
            fx.Strength = strength;
            fx.Update(r, dt, firstPerson, show, onLift);
            _frame.style.opacity = (float)fx.FrameOpacity;
            if (fx.FrameOpacity > 0) ShowFrame(lensSwatch);
            el.style.display = fx.Shown || fx.FrameOpacity > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (!fx.Shown) return;
            Frost();
            Flakes();
            _dark.style.opacity = fx.Dark > 0.01 ? (float)fx.Dark : 0;
        }

        public void Hide()
        {
            fx.Update(default, 0, false, false, false);
            el.style.display = DisplayStyle.None;
        }

        void ShowFrame(int? swatch)
        {
            if (!_frameBuilt)
            {
                if (!_art.IsCompleted) return; // the frame shows once its masks are ready
                _frameBuilt = true;
                var art = _art.Result;
                foreach (var (e, mask) in new[] { (_frameDark, art.Dark), (_tint, art.Tint), (_light, art.Light) })
                {
                    e.style.backgroundImage = Mask(mask, art.Size, art.Size);
                    Stretch(e);
                }
            }
            int lens = swatch ?? -1;
            if (lens == _lens) return;
            _lens = lens;
            _tint.style.opacity = swatch == null ? 0 : 1;
            if (swatch is int c)
                _tint.style.unityBackgroundImageTintColor = (Color)new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
        }

        /// <summary>the frost, remade at the screen's size (TS remakes its canvas when the window changes)</summary>
        void Frost()
        {
            bool on = fx.Frost > GoggleFx.FrostShown;
            _frost.style.opacity = on ? (float)Math.Min(GoggleFx.FrostMax, fx.Frost) : 0;
            if (!on) return;
            var size = new Vector2Int(Math.Max(1, Screen.width), Math.Max(1, Screen.height));
            if (_frostTex != null && size == _frostSize) return;
            _frostSize = size;
            if (_frostTex != null) UnityEngine.Object.Destroy(_frostTex);
            _frostTex = Mask(GoggleArt.Frost(size.x, size.y, _random.NextDouble), size.x, size.y);
            _frost.style.backgroundImage = _frostTex;
            Stretch(_frost);
        }

        void Flakes()
        {
            if (_dotTex == null) _dotTex = Mask(GoggleArt.Dot(DotSize), DotSize, DotSize);
            var list = fx.Flakes;
            var size = el.layout.size;
            while (_flakeEls.Count < list.Count)
            {
                var e = new VisualElement { pickingMode = PickingMode.Ignore };
                e.style.position = Position.Absolute;
                e.style.backgroundImage = _dotTex;
                Stretch(e);
                _flakes.Add(e);
                _flakeEls.Add(e);
            }
            for (int i = 0; i < _flakeEls.Count; i++)
            {
                var e = _flakeEls[i];
                bool on = i < list.Count;
                e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (!on) continue;
                var f = list[i];
                float rad = (float)(f.Size * GoggleFx.Perspective(f));
                e.style.left = (float)(f.X * size.x) - rad;
                e.style.top = (float)(f.Y * size.y) - rad;
                e.style.width = e.style.height = 2 * rad;
                e.style.unityBackgroundImageTintColor = new Color(1, 1, 1, (float)GoggleFx.Opacity(f));
            }
        }

        static void Stretch(VisualElement e) => e.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));

        /// <summary>a white texture with the mask as its alpha (row 0 of the mask at the top)</summary>
        static Texture2D Mask(float[] alpha, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[(h - 1 - y) * w + x] = new Color32(255, 255, 255, (byte)Math.Round(Mathf.Clamp01(alpha[y * w + x]) * 255));
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
    }
}
