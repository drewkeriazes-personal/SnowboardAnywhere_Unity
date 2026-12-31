using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>One outfit to pick, a preset or the player's own, in the colours ("#rrggbb") the rider would have on in it.</summary>
    public sealed class OutfitTile
    {
        /// <summary>the Preset row's value for it</summary>
        public string Value { get; internal set; }
        public string Name { get; internal set; }
        public bool Worn { get; internal set; }
        /// <summary>the player's own that was picked and has been changed since</summary>
        public bool Changed { get; internal set; }
        public string Helmet { get; internal set; }
        /// <summary>null for Auto, whose lens depends on the weather</summary>
        public string Goggles { get; internal set; }
        public string Jacket { get; internal set; }
        public string Gloves { get; internal set; }
        public string Pants { get; internal set; }
        public string Board { get; internal set; }
    }

    /// <summary>
    /// An outfit tried on: the settings hold it, unsaved, for the rider to wear, until it is worn for good or what he had
    /// on is put back. Written through the Preset row, so a tile is one of that row's options. Plain C#, no UnityEngine.
    /// </summary>
    public sealed class OutfitTryOn
    {
        static readonly Row Outfit = SettingsRows.ById(SettingsRows.Outfit);
        /// <summary>all that putting an outfit on writes</summary>
        static readonly string[] Writes = { "outfit", "goggleLens", OwnOutfits.PickKey };

        readonly Settings _settings;
        object[] _was;

        public OutfitTryOn(Settings settings) { _settings = settings; }

        public bool Trying => _was != null;

        /// <summary>every outfit there is: the presets, then the player's own; not the row's Custom, which puts nothing on</summary>
        public static List<OutfitTile> Tiles(Settings s)
        {
            string worn = (string)Outfit.get(s), picked = OwnOutfits.Picked(s)?.Name;
            return Outfit.opts(s).Where(o => (string)o.v != "").Select(o =>
            {
                // read off a copy with it on: a preset keeps the pieces worn, and an outfit may leave the lens alone
                var on = s.Copy();
                Outfit.set(on, o.v);
                var outfit = on.obj("outfit");
                string C(string k) => outfit[k] as string;
                string value = (string)o.v, lens = SettingsRows.LENSES.FirstOrDefault(l => l.id == on.str("goggleLens")).swatch;
                return new OutfitTile
                {
                    Value = value, Name = o.label, Worn = value == worn,
                    Changed = value != worn && picked != null && value == SettingsRows.OwnValue(picked),
                    Helmet = C("helmet"), Goggles = string.IsNullOrEmpty(lens) ? null : lens, Jacket = C("jacket"),
                    Gloves = C("gloves"), Pants = C(RiderLook.FromOutfit(outfit).OnePiece ? "jacket" : "pants"), Board = C("board"),
                };
            }).ToList();
        }

        /// <summary>on for a look; the one already worn puts nothing on, so a lens picked by hand stays</summary>
        public void Try(string value)
        {
            PutBack();
            if (value == (string)Outfit.get(_settings)) return;
            _was = Writes.Select(k => _settings[k]).ToArray();
            Outfit.set(_settings, value);
        }

        /// <summary>worn from now on: nothing puts it back</summary>
        public void Wear(string value)
        {
            PutBack();
            Outfit.set(_settings, value);
        }

        /// <summary>what he wore before the first try, on again; false when nothing was being tried</summary>
        public bool PutBack()
        {
            if (_was == null) return false;
            for (int i = 0; i < Writes.Length; i++)
                if (_was[i] == null) _settings.v.Remove(Writes[i]);
                else _settings[Writes[i]] = _was[i];
            _was = null;
            return true;
        }
    }
}
