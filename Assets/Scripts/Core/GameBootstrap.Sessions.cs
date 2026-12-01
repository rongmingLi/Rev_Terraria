using System;
using System.Collections;
using System.IO;
using TerrariaMod.SaveIO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TerrariaMod.Core
{
    public partial class GameBootstrap
    {
        private SessionLibrary _sessionLibrary;
        private string _selectedPlayerPath;
        private string _selectedWorldPath;
        private bool _hardcoreDeathReturning;
        public bool IsDevelopmentSession { get; private set; }

        public void EnterSession(string playerPath, string worldPath)
        {
            // Read both before changing the active session or creating game objects.
            if (File.Exists(playerPath + ".dead")) throw new InvalidOperationException("这名硬核角色已经死亡");
            var player = PlayerSaveIO.LoadFullPlayer(playerPath);
            var world = WorldSaveIO.LoadWorld(worldPath);
            if (!SessionLibrary.CanEnterWorld(player.Difficulty, world.GameMode))
                throw new InvalidOperationException("旅行角色只能进入旅行世界，其他角色只能进入非旅行世界");
            _selectedPlayerPath = playerPath;
            _selectedWorldPath = worldPath;
            IsDevelopmentSession = false;
            _playerSave = player;
            _world = world;
            _activeWorldFileName = Path.GetFileName(worldPath);
            if (_worldCtrl == null) CreateSubSystems();
            _inventory.ImportFromSave(_playerSave);
            BindLoadedWorldToSystems(buildTestPool: false);
        }

        public void EnterTutorial()
        {
            IsDevelopmentSession = true;
            if (_worldCtrl == null) CreateSubSystems();
            _selectedPlayerPath = Path.Combine(SaveRoot, "TutorialPlayer.plr");
            _selectedWorldPath = null;
            ResetToTutorial();
        }

        private void ApplyCharacterDeathRules()
        {
            if (IsDevelopmentSession || _selectedPlayerPath == null || _playerSave == null) return;
            if (_playerSave.Difficulty == 3) return;
            if (_playerSave.Difficulty == 0)
            {
                long coins = _inventory.GetTotalCopper();
                long lost = _world.GameMode == 2 ? coins : coins * (_world.GameMode == 1 ? 75 : 50) / 100;
                _inventory.TrySpendCopper(lost);
                for (int id = TerrariaMod.ID.ItemID.PlatinumCoin; id >= TerrariaMod.ID.ItemID.CopperCoin; id--)
                {
                    long unit = TerrariaMod.Player.InventoryModel.GetCoinValue(id);
                    int stack = (int)(lost / unit);
                    lost %= unit;
                    if (stack > 0) _worldCtrl.SpawnDrop(id, stack, _player.Center);
                }
                return;
            }
            _inventory.ExportToSave(_playerSave);
            foreach (var slot in _playerSave.Inventory) Drop(slot);
            foreach (var slot in _playerSave.Armor) Drop(slot);
            foreach (var slot in _playerSave.Dye) Drop(slot);
            Array.Clear(_playerSave.Inventory, 0, _playerSave.Inventory.Length);
            Array.Clear(_playerSave.Armor, 0, _playerSave.Armor.Length);
            Array.Clear(_playerSave.Dye, 0, _playerSave.Dye.Length);
            _inventory.ImportFromSave(_playerSave);
            if (_playerSave.Difficulty == 2)
            {
                File.WriteAllText(_selectedPlayerPath + ".dead", DateTime.UtcNow.ToString("O"));
                if (!_hardcoreDeathReturning)
                {
                    _hardcoreDeathReturning = true;
                    StartCoroutine(ReturnToMenuAfterHardcoreDeath());
                }
            }
            else
            {
                _inventory.AddItem(TerrariaMod.ID.ItemID.CopperShortsword, 1);
                _inventory.AddItem(TerrariaMod.ID.ItemID.CopperPickaxe, 1);
                _inventory.AddItem(TerrariaMod.ID.ItemID.CopperAxe, 1);
            }

            void Drop(SavedItemSlot slot)
            {
                if (slot.ItemId > 0 && slot.Stack > 0)
                    _worldCtrl.SpawnDrop(slot.ItemId, slot.Stack, _player.Center, slot.Prefix);
            }
        }

        private IEnumerator ReturnToMenuAfterHardcoreDeath()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            SaveAndReturnToMenu();
        }

        public void SaveAndReturnToMenu()
        {
            try
            {
                SaveSession();
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _hud?.ShowToast("保存失败，请重试：" + e.Message, 5f);
            }
        }
    }
}
