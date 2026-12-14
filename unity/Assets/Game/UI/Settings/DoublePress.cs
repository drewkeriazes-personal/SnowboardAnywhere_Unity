namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// A button that acts on its second press: the first arms it, a second on the same target within 3 s fires. The
    /// settings screen's resets use it. Times are the caller's clock in seconds, kept in float as Unity's realtime clock is.
    /// </summary>
    public sealed class DoublePress
    {
        const float Window = 3;

        float _at;

        /// <summary>the target pressed once and waiting for its second press, or null</summary>
        public string Armed { get; private set; }

        /// <summary>true when this press fires (and disarms); otherwise it arms <paramref name="target"/></summary>
        public bool Press(string target, float now)
        {
            if (Armed != null && Armed == target && now - _at < Window)
            {
                Armed = null;
                return true;
            }
            Armed = target;
            _at = now;
            return false;
        }

        /// <summary>disarms once the window has run out; true when that just happened</summary>
        public bool Expire(float now)
        {
            if (Armed == null || now - _at < Window) return false;
            Armed = null;
            return true;
        }

        public void Clear() => Armed = null;
    }
}
