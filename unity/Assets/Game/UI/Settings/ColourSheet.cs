using System;
using UnityEngine;
using UnityEngine.UIElements;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The colour wheel for one colour row, used by Settings and the gear room: the disc, the brightness bar, the old and
    /// new colour, a hex box and the recent colours. The row's setting changes as you move, for the rider to wear, and
    /// is only kept (and saved, by the caller) on Use; any other way out puts the old colour back.
    /// </summary>
    public sealed class ColourSheet : SideSheet
    {
        /// <summary>the digits of a whole hex: a shorter one is still being typed</summary>
        const int WholeHex = 6;
        const float StickFree = 0.2f;
        /// <summary>the outfit's colour rows from the head down</summary>
        static readonly string[] Down =
        {
            "outfit.helmet", SettingsRows.FaceColour, "outfit.jacket", "outfit.gloves", "outfit.pants", "outfit.board",
        };

        readonly ColourWheel _wheel;
        readonly BrightBar _bright;
        readonly VisualElement _old, _new, _recent, _recentRow, _outfit;
        VisualElement _band;
        readonly TextField _hex;
        readonly Label _name;

        ColourPick _pick;
        Settings _settings;
        Row _row;
        Action _moved;
        Action<bool> _closed;
        bool _stickHeld;

        public ColourSheet() : base("colours")
        {
            var top = SettingsScreen.Add(panel, "wheelrow");
            _wheel = new ColourWheel((x, y) => Pointed(_wheel, () => _pick.Point(x, y))) { name = "wheel" };
            _wheel.AddToClassList("nav");
            top.Add(_wheel);
            var side = SettingsScreen.Add(top, "side");
            var pair = SettingsScreen.Add(side, "pair");
            (_old, _new) = (Swatch(pair, "Was"), Swatch(pair, "Now"));
            _name = SettingsScreen.Text(side, "colourname", "");
            _hex = Box(side, "hex", WholeHex + 1);
            _hex.RegisterValueChangedCallback(e => { if (e.newValue.Trim().TrimStart('#').Length == WholeHex) Try(e.newValue); });

            SettingsScreen.Text(panel, "cap", "BRIGHTNESS");
            _bright = new BrightBar(v => Pointed(_bright, () => _pick.Bright(v))) { name = "bright" };
            _bright.AddToClassList("nav");
            panel.Add(_bright);

            _recentRow = SettingsScreen.Add(panel, "recentrow");
            SettingsScreen.Text(_recentRow, "cap", "RECENT");
            _recent = SettingsScreen.Add(_recentRow, "recent");

            _outfit = SettingsScreen.Add(panel, "outfit");
            SettingsScreen.Add(panel, "spacer");
            var acts = SettingsScreen.Add(panel, "acts");
            Act(acts, "colour-use", "USE", Keep).AddToClassList("primary");
            Act(acts, "colour-default", "DEFAULT", ToDefault);
            Act(acts, "colour-cancel", "CANCEL", Cancel);
            Finish();

            nav.primary = () => _wheel;
            nav.onIntent = Intend;
            nav.onFrame = Steer;
            nav.takesStick = true;
            nav.onFocus = e =>
            {
                Type(e);
                if (e != _hex && _pick != null) _hex.SetValueWithoutNotify(_pick.Hex);
            };
        }

        static VisualElement Swatch(VisualElement parent, string label)
        {
            var half = SettingsScreen.Add(parent, "half");
            var swatch = SettingsScreen.Add(half, "swatch");
            SettingsScreen.Text(half, "cap", label.ToUpperInvariant());
            return swatch;
        }

        /// <summary>
        /// The outfit from the head down as bands of colour, the picked piece among them. Over a paused ride the rider may
        /// be small, turned away or behind something, and over the menu he is not there at all.
        /// </summary>
        void Bands(bool show)
        {
            _outfit.Clear();
            _band = null;
            _outfit.style.display = show ? StyleKeyword.Null : DisplayStyle.None;
            if (!show) return;
            foreach (string id in Down)
            {
                var row = SettingsRows.ById(id);
                if (row.off?.Invoke(_settings) != null) continue;
                var band = SettingsScreen.Add(_outfit, "band");
                band.name = "band-" + id;
                band.EnableInClassList("big", id == "outfit.jacket" || id == "outfit.pants");
                band.EnableInClassList("on", id == _row.id);
                SettingsScreen.Text(band, "lbl", row.label);
                var fill = SettingsScreen.Add(band, "fill");
                fill.style.backgroundColor = Colour(SettingsRows.Str(row.get(_settings)));
                if (id == _row.id) _band = fill;
            }
        }

        /// <param name="moved">the setting holds another colour, not saved: show it on the rider</param>
        /// <param name="closed">the sheet is shut; true when the colour was kept and wants saving</param>
        public void Open(VisualElement over, bool covers, Settings settings, Row row, string title, Action moved, Action<bool> closed)
        {
            if (IsOpen) return;
            (_settings, _row, _moved, _closed) = (settings, row, moved, closed);
            _pick = new ColourPick(SettingsRows.Str(row.get(settings)));
            _stickHeld = true;
            _old.style.backgroundColor = Colour(_pick.Hex);
            _recent.Clear();
            var recent = OwnOutfits.Recent(settings);
            foreach (string hex in recent)
            {
                var b = SettingsScreen.Btn(_recent, "rc", "", () => Try(hex));
                b.AddToClassList("nav");
                b.style.backgroundColor = Colour(hex);
            }
            _recentRow.style.display = recent.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _hex.SetValueWithoutNotify(_pick.Hex);
            Bands(covers); // the gear room has the rider himself
            Show(over, covers, "Colour wheel", title);
            Draw();
        }

        // ---------------------------------------------------------------- moving

        /// <summary>a hex put on the wheel; false when it is not one</summary>
        public bool Try(string hex)
        {
            if (!_pick.Set(hex)) return false;
            Moved();
            return true;
        }

        void ToDefault() => Try(SettingsRows.Str(_row.get(Settings.Defaults())));

        void Pointed(VisualElement on, Action to)
        {
            nav.Focus(on, false);
            to();
            Moved();
        }

        void Moved()
        {
            Draw();
            _row.set(_settings, _pick.Hex);
            _moved();
        }

        void Draw()
        {
            _wheel.Mark(_pick);
            _bright.Mark(_pick);
            _new.style.backgroundColor = Colour(_pick.Hex);
            if (_band != null) _band.style.backgroundColor = Colour(_pick.Hex);
            _name.text = ColourNames.Of(_pick.Hex);
            if (nav.focused != _hex) _hex.SetValueWithoutNotify(_pick.Hex);
        }

        /// <summary>the left stick steers the marker and the triggers the brightness, wherever the focus is</summary>
        void Steer(DeviceSnapshot d, float dt)
        {
            // still held from walking the rows: it steers once it has been let go
            if (_stickHeld) _stickHeld = d.StickX * d.StickX + d.StickY * d.StickY > StickFree * StickFree;
            else if (_pick.Push(d.StickX, d.StickY, dt)) Pointed(_wheel, () => { });
            int by = (d.PadHeld(PAD.RT) ? 1 : 0) - (d.PadHeld(PAD.LT) ? 1 : 0);
            if (by == 0) return;
            _pick.Brighten(by, dt);
            Moved();
        }

        bool Intend(Intent i, bool down)
        {
            if (!down) return false;
            var f = nav.focused;
            int d = i == Intent.right || i == Intent.up ? 1 : -1;
            switch (i)
            {
                case Intent.left: case Intent.right:
                    if (f == _wheel) _pick.StepHue(d);
                    else if (f == _bright) _pick.StepBright(d);
                    else return false;
                    Moved();
                    return true;
                case Intent.up: case Intent.down:
                    // the D-pad walks on from the wheel, its stick doing the fine work; the arrows have Tab for that
                    if (f != _wheel || MenuNav.lastWasPad) return false;
                    _pick.StepSat(d);
                    Moved();
                    return true;
                case Intent.select:
                    if (f is Button) return false;
                    if (f != _hex || Try(_hex.value)) Keep();
                    else _hex.SetValueWithoutNotify(_pick.Hex);
                    return true;
                case Intent.putBack:
                    ToDefault();
                    return true;
                default: return false;
            }
        }

        // ---------------------------------------------------------------- out

        protected override void Back() => Cancel();

        public void Keep()
        {
            bool changed = _pick.Hex != _pick.Old;
            if (changed)
            {
                _row.set(_settings, _pick.Hex);
                OwnOutfits.AddRecent(_settings, _pick.Hex);
            }
            Shut(changed);
        }

        /// <summary>shut with the old colour back; nothing when it is not open</summary>
        public void Cancel()
        {
            if (!IsOpen) return;
            _row.set(_settings, _pick.Old);
            _moved();
            Shut(false);
        }

        void Shut(bool kept)
        {
            Hide();
            _closed(kept);
        }

        protected override (string what, string label)[] HintList => new[]
        {
            ("wheel", "Colour"), ("bright", "Brightness"), ("tab", "Next"), ("select", "Use"), ("putback", "Default"), ("back", "Cancel"),
        };
    }
}
