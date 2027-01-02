using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The local's other friend, cross-legged on the floor at a game in every scene: an adventure when he is alone, a race when the
    /// local is down there with him. He grins when it goes well and looks over when you change something.
    /// </summary>
    sealed class GearGamer
    {
        readonly Transform _room;
        readonly GearRoomShell _shell;
        readonly LocalView _view;
        readonly LocalManners _manners;
        readonly HeldPad _pad;

        public GearGamer(Transform room, GearRoomShell shell, int seed)
        {
            (_room, _shell) = (room, shell);
            _view = new LocalView(room, LocalModel.Mate);
            _view.Root.name = "local friend";
            _view.Root.localPosition = LocalSpot.Gamer.At;
            _view.Root.localRotation = LocalSpot.Gamer.Turn;
            _manners = new LocalManners(LocalScene.Game, seed);
            _pad = new HeldPad(_view, shell.Pads[0], seed);
        }

        /// <summary>he is in the room: not while you ride as him, and the game runs on by itself</summary>
        public bool Here
        {
            set
            {
                _view.Visible = value;
                _pad.Show(value);
            }
        }

        public void Notice() => _manners.Notice();

        /// <param name="still">Reduce motion: he only breathes and blinks, and the game waits</param>
        /// <param name="you">the camera (world): who he looks round at</param>
        /// <param name="other">the local's turn in the game, when he plays</param>
        public void Frame(float dt, bool still, Vector3 you, float other)
        {
            if (still) _manners.Eyes(dt);
            else
            {
                _manners.Pleased = _pad.Pleased;
                _manners.Frame(dt);
            }
            _view.Rest();
            _view.Turn("Spine1", -0.5f * Mathf.Sin(_pad.Time * 1.4f), 0, 0);
            _view.LookAt(Vector3.Lerp(_room.TransformPoint(GearRoomShell.GameScreen), you, _manners.Glance),
                Mathf.Lerp(0.8f, 1, _manners.Glance));
            _pad.Hold(dt, still);
            _view.Face(_manners.Smile, _manners.Brows, _manners.Blink);
            _shell.Play(_pad.Time, _pad.Turn, other);
        }

        public void Destroy() => _view.Destroy();
    }
}
