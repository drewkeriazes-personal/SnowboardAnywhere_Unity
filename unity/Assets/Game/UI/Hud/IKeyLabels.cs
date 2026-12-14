namespace SnowboardAnywhere.Game.UI
{
    /// <summary>How an action's key reads in a hint or prompt: the controller's glyphs while one is in use, else the bound keys.</summary>
    public interface IKeyLabels
    {
        /// <summary>the action's buttons while a pad is in use, else every bound key, marked as a key</summary>
        string K(string action);
        /// <summary>the action's first key binding only, unmarked (the walk cluster reads "WASD")</summary>
        string K1(string action);
        /// <summary>the action's controller buttons, "" on the keyboard or with none bound</summary>
        string PadKey(string action);
        /// <summary>every key bound to the action as text, "" with none</summary>
        string Keys(string action);
        /// <summary>one controller button (the standard mapping's index)</summary>
        string Pg(int button);
        /// <summary>a stick, 'L' or 'R'</summary>
        string Stick(char side);
    }
}
