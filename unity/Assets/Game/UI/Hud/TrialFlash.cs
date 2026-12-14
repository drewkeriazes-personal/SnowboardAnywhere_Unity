using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The time trial's start, big in the upper middle of the screen: GO with the course under it, held then faded, so a
    /// start reads with the sound off.
    /// </summary>
    public sealed class TrialFlash
    {
        /// <summary>how long it shows, and the fade at its end (s)</summary>
        public const double Seconds = 1.6, Fade = 0.5;

        public readonly Label el = new Label { name = "trial-flash", pickingMode = PickingMode.Ignore, enableRichText = true };
        double _left;

        public TrialFlash()
        {
            var s = el.style;
            s.position = Position.Absolute;
            s.left = 0;
            s.right = 0;
            s.top = new Length(22, LengthUnit.Percent);
            s.fontSize = 120;
            s.unityFontStyleAndWeight = FontStyle.Bold;
            s.unityTextAlign = TextAnchor.MiddleCenter;
            s.color = new Color(1, 0.82f, 0.25f);
            s.textShadow = new TextShadow { offset = new Vector2(0, 4), blurRadius = 12, color = new Color(0, 0, 0, 0.7f) };
            Hide();
        }

        public bool Shown => _left > 0;
        public string Text => el.text;

        /// <summary>the run on <paramref name="course"/> has started</summary>
        public void Show(string course)
        {
            el.text = $"GO\n<size=40><color=#ffffff><noparse>{course}</noparse></color></size>";
            _left = Seconds;
            el.style.opacity = 1;
            el.style.display = DisplayStyle.Flex;
        }

        public void Tick(double dt)
        {
            if (_left <= 0) return;
            _left -= dt;
            if (_left <= 0) Hide();
            else el.style.opacity = (float)System.Math.Min(1, _left / Fade);
        }

        public void Hide()
        {
            _left = 0;
            el.style.display = DisplayStyle.None;
        }
    }
}
