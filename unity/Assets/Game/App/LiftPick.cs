using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The lift picker's rules (TS LiftPickState) and the lift prompt's names and keys, over <see cref="LiftKeys"/>: E in
    /// the zones of two or more lifts opens the picker with the lifts nearest first, a pick boards that lift, the frame
    /// the picker picked or closed is muted, so its E, Enter or Esc is not also a ride press (TS consumes the key), and
    /// the controller buttons held then read as up until let go (TS padMute). The frame comes in as an argument; LiftFlow
    /// reads it from Unity and draws through <see cref="ILiftPickerView"/>.
    /// </summary>
    sealed class LiftPick
    {
        readonly ILiftPickerView _view;
        readonly Func<LiftLine, string> _name;
        readonly IKeyLabels _keys;
        readonly Action _mutePad;
        /// <summary>-1 so that no frame, frame 0 included, is muted before the first pick or close</summary>
        int _pickerFrame = -1;

        /// <param name="name">a lift's name as the pack has it, or null</param>
        /// <param name="mutePad">the ride's controller buttons held now read as up until let go</param>
        public LiftPick(ILiftPickerView view, Func<LiftLine, string> name, IKeyLabels keys, Action mutePad)
        {
            _view = view;
            _name = name;
            _keys = keys;
            _mutePad = mutePad;
        }

        public bool Picking => _view.IsOpen;

        /// <summary><paramref name="frame"/> is the one the picker picked or closed on</summary>
        public bool PickerFrame(int frame) => frame == _pickerFrame;

        /// <summary>
        /// E (<paramref name="pressed"/>) as the ride frame's interact (<see cref="LiftKeys.Interact"/>); in the zones of
        /// two or more lifts it opens the picker instead and returns false
        /// </summary>
        public bool Interact(bool pressed, int frame, LiftRide lift, Rider rider, bool detached, bool outrunRunning, bool metric,
            string liftKey)
        {
            var press = LiftKeys.Interact(pressed, lift, PickerFrame(frame), detached, outrunRunning);
            if (press == LiftPress.OpenPicker) _view.Show(Choices(lift, rider, metric), liftKey);
            return press == LiftPress.Interact;
        }

        /// <summary>the picker picked choice <paramref name="index"/>: board it, if the list still has it</summary>
        public void Picked(int index, int frame, LiftRide lift, Rider rider)
        {
            _pickerFrame = frame;
            _mutePad();
            if (lift != null && index < lift.choices.Count) lift.boardLift(rider, lift.choices[index]);
        }

        /// <summary>the picker closed without a pick (hiding it as the ride leaves is not a close)</summary>
        public void Closed(int frame)
        {
            _pickerFrame = frame;
            _mutePad();
        }

        /// <summary>the interact key while the picker is open, when it is rebound off E (MenuNav reads E itself)</summary>
        public void PickerKey(bool pressed, int frame)
        {
            if (pressed && !PickerFrame(frame)) _view.PickFocused();
        }

        /// <summary>the picker's rows for the lifts in reach, in the ride's order (nearest first)</summary>
        public IReadOnlyList<LiftChoice> Choices(LiftRide lift, Rider rider, bool metric) => lift.choices.Select(l => new LiftChoice
        {
            Name = _name(l), Kind = KindName(l.kind),
            Dist = ContextPrompt.Distance(Geom2D.Length(l.bottom[0] - rider.X, l.bottom[1] - rider.Y), metric),
        }).ToList();

        /// <summary>a lift's kind in the list (TS LiftPicker KIND)</summary>
        public static string KindName(LiftKind k) => k switch
        {
            LiftKind.gondola => "gondola",
            LiftKind.surface => "surface lift",
            LiftKind.carpet => "carpet",
            _ => "chairlift",
        };

        /// <summary>the prompt for this frame ("" for none): <paramref name="state"/> with the lift names and keys filled in</summary>
        public string Prompt(ContextPromptState state)
        {
            state.Name = _name;
            state.Key = _keys.K;
            state.PadKey = _keys.PadKey;
            state.Keys = _keys.Keys;
            return ContextPrompt.Text(state);
        }
    }
}
