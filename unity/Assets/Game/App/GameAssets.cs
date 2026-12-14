using SnowboardAnywhere.Game.Riding;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// What the game draws and reads with, referenced from Main.unity so a player build carries it
    /// (Assets/Game/App/GameAssets.asset, refreshed by MainScene.Build): the ride scene's materials and shaders, the main
    /// camera prefab and the ride bindings.
    /// </summary>
    public sealed class GameAssets : ScriptableObject
    {
        [SerializeField] RideAssets _ride = new RideAssets();
        [SerializeField, Tooltip("The main camera (Camera, AudioListener); the ride scene adds the ride camera and the lens to it")]
        Camera _cameraPrefab;
        [SerializeField] InputActionAsset _actions;

        public RideAssets Ride { get => _ride; set => _ride = value; }
        public Camera CameraPrefab { get => _cameraPrefab; set => _cameraPrefab = value; }
        public InputActionAsset Actions { get => _actions; set => _actions = value; }

        /// <summary>the main camera, from the prefab</summary>
        public Camera NewCamera()
        {
            var cam = Instantiate(_cameraPrefab);
            cam.name = "Camera";
            return cam;
        }
    }
}
