using TerrariaMod.Data;
using TerrariaMod.Player;
using TerrariaMod.SaveIO;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public sealed class StartupCharacterPreview : MonoBehaviour
    {
        private PlayerController2D _player;
        private Camera _camera;
        private RenderTexture _texture;
        private int _mainMask;
        private Camera _main;

        public void Initialize(GameContentCatalog catalog, PlayerSaveData appearance, RawImage target)
        {
            var inventory = new InventoryModel(null);
            var avatar = new GameObject("PreviewPlayer");
            avatar.transform.SetParent(transform, false);
            _player = avatar.AddComponent<PlayerController2D>();
            _player.Initialize(new WorldMap(64, 64), inventory, catalog);
            _player.enabled = false;
            _player.transform.position = new Vector3(0, 0, 0);
            _main = Camera.main;
            if (_main != null) { _mainMask = _main.cullingMask; _main.cullingMask &= ~(1 << 30); }
            foreach (Transform child in avatar.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
            var cameraGo = new GameObject("PreviewCamera");
            cameraGo.transform.SetParent(transform, false);
            _camera = cameraGo.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 2.2f;
            _camera.transform.position = new Vector3(0, 1.4f, -10);
            _camera.cullingMask = 1 << 30;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.07f, 0.11f, 0.24f, 1f);
            _texture = new RenderTexture(220, 300, 16) { filterMode = FilterMode.Point };
            _texture.Create();
            _camera.targetTexture = _texture;
            target.texture = _texture;
            Refresh(appearance);
        }

        public void Refresh(PlayerSaveData appearance) => _player.BindSaveData(appearance);

        private void OnDestroy()
        {
            if (_main != null) _main.cullingMask = _mainMask;
            if (_camera != null) _camera.targetTexture = null;
            if (_texture != null) { _texture.Release(); Destroy(_texture); }
        }
    }
}
