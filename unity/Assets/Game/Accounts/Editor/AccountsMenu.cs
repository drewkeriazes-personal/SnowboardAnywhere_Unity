using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>U-78: the Editor's way to the sign-in panel, as the player's -accounts flag is.</summary>
    static class AccountsMenu
    {
        const string Item = "SnowboardAnywhere/Accounts/Show sign-in panel (Play mode)";

        [MenuItem(Item)]
        static void Show() => Accounts.ShowPanel();

        [MenuItem(Item, true)]
        static bool CanShow() => Application.isPlaying;
    }
}
