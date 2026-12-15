using System.Collections.Generic;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>one lift in the picker's list: its name, its kind ("chairlift") and how far its loading point is</summary>
    public struct LiftChoice
    {
        public string Name, Kind, Dist;
    }

    /// <summary>The lift picker as its rules see it (LiftPicker draws it).</summary>
    public interface ILiftPickerView
    {
        bool IsOpen { get; }

        /// <summary>open with the lifts in range, nearest first; <paramref name="liftKey"/> is the interact key as the hint shows it</summary>
        void Show(IReadOnlyList<LiftChoice> lifts, string liftKey);

        /// <summary>board the focused lift (the nearest when nothing has focus)</summary>
        void PickFocused();
    }
}
