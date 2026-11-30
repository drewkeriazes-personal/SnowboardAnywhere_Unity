using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The game's tuning a designer touches, edited in the Inspector on Assets/Game/App/GameConfig.asset (made by
    /// MainScene.Build, kept once it exists): the resort and run the game opens on, and the modes' drop-in and end-card
    /// timing. The defaults are TS's.
    /// </summary>
    [CreateAssetMenu(menuName = "SnowboardAnywhere/Game config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        [Tooltip("A folder of packs (packs/<slug>/meta.json) read after the installed ones. Blank: the SBA_PACKS variable, else <repo>/../packs")]
        [SerializeField] string _packsDir = "";
        [Tooltip("The resort opened when none was ridden last")]
        [SerializeField] string _defaultPack = "vail";
        [Tooltip("The run RIDE starts at (RunStart, the TS time trial's way); a resort without it starts at its highest named run")]
        [SerializeField] string _startRun = "Born Free";
        [Tooltip("Time trial: metres back up the course line from the start gate where the rider drops in (TS TimeTrialMode.place)")]
        [SerializeField] double _trialRunUp = 6;
        [Tooltip("Outrun: seconds after the escape before the end card (TS OutrunMode)")]
        [SerializeField] double _escapedCardAfter = 2.5;
        [Tooltip("Outrun: how long the start toast stays up (ms)")]
        [SerializeField] int _outrunToastMs = 3000;
        [Tooltip("-menuStill: seconds the menu is live before the still, unless -menuStillAt says")]
        [SerializeField] float _menuStillAt = 8;

        public string PacksDir => _packsDir;
        public string DefaultPack => _defaultPack;
        public string StartRun => _startRun;
        public double TrialRunUp => _trialRunUp;
        public double EscapedCardAfter => _escapedCardAfter;
        public int OutrunToastMs => _outrunToastMs;
        public float MenuStillAt => _menuStillAt;
    }
}
