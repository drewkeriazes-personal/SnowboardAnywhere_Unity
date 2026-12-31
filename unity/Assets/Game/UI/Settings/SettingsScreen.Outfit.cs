namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The settings screen's sheets: the colour wheel for a colour row, and the outfits as tiles.</summary>
    public sealed partial class SettingsScreen
    {
        public ColourSheet Colours { get; } = new ColourSheet();
        public OutfitSheet Outfits { get; } = new OutfitSheet();

        /// <summary>over a ride the screens step aside, so the rider shows the colour</summary>
        public void PickColour(Row r)
        {
            if (r.off?.Invoke(s) != null) return;
            Peek(true);
            Colours.Open(el, true, s, r, r.label, () => o?.onPreview?.Invoke(), kept =>
            {
                Peek(false);
                if (kept) Commit(r.What);
                else FillAll();
            });
        }

        void OpenOutfits()
        {
            Peek(true);
            Outfits.Open(el, true, s, () => o?.onPreview?.Invoke(), worn =>
            {
                if (worn) Commit("outfit");
                else o?.onChange?.Invoke("save");
            }, () =>
            {
                Peek(false);
                FillAll();
            });
        }

        /// <summary>the screen is closing under them: a colour not kept goes back</summary>
        void CloseSheets()
        {
            Colours.Cancel();
            Outfits.Close();
        }
    }
}
