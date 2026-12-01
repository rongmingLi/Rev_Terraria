using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class GameHUD
    {

        private const string AutoSwingPrefKey = "TerrariaMod.AutoSwing";
        private Text _invincibilityButtonText;

        private void BuildIngameOptionsMenu(Transform canvasRoot)
        {
            if (PlayerPrefs.HasKey(AutoSwingPrefKey))
                TerrariaInput.ForceAutoSwing = PlayerPrefs.GetInt(AutoSwingPrefKey, 0) != 0;

            _optionsMenuPanel = CreatePanel("IngameOptionsMenu", canvasRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(336f, 596f), SlateDark);
            var title = CreateText("MenuTitle", _optionsMenuPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(304f, 26f), 16, AmberSelect, TextAnchor.MiddleCenter);
            title.text = "游戏设置 (Settings)";
            var tOutline = title.gameObject.AddComponent<Outline>();
            tOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            tOutline.effectDistance = new Vector2(1.2f, -1.2f);

            CreateActionButton("SaveBtn", _optionsMenuPanel.transform, new Vector2(20f, -52f), new Vector2(142f, 38f), "保存进度", () =>
            {
                _bootstrap?.SaveSession();
                _optionsMenuPanel.SetActive(false);
            }, _spIconSave);
            CreateActionButton("ExitBtn", _optionsMenuPanel.transform, new Vector2(174f, -52f), new Vector2(142f, 38f), "保存并退出", () =>
            {
                _bootstrap?.SaveAndReturnToMenu();
                _optionsMenuPanel.SetActive(false);
            }, _spIconReload);
            if (_bootstrap != null && !_bootstrap.IsDevelopmentSession)
            {
                bool showInvincibility = _bootstrap.CanUsePlayerInvincibility;
                _optionsMenuPanel.GetComponent<RectTransform>().sizeDelta = new Vector2(336f, 244f);
                CreateActionButton("TouchBtn", _optionsMenuPanel.transform, new Vector2(20f, -98f), new Vector2(142f, 38f), "虚拟触控", ToggleTouchControls, _spIconTouch);
                CreateActionButton("AutoSwingBtn", _optionsMenuPanel.transform, new Vector2(174f, -98f), new Vector2(142f, 38f), "自动挥舞：关", ToggleAutoSwing);
                _autoSwingBtnText = _optionsMenuPanel.transform.Find("AutoSwingBtn")?.GetComponentInChildren<Text>();
                RefreshAutoSwingButtonLabel();
                if (showInvincibility)
                {
                    BuildInvincibilityButton(20f, -144f, 142f);
                    CreateActionButton("TimeBtn", _optionsMenuPanel.transform, new Vector2(174f, -144f), new Vector2(142f, 38f), "切换昼夜", () => _bootstrap?.ToggleDayNight(), _spIconTime);
                }
                else
                {
                    CreateActionButton("TimeBtn", _optionsMenuPanel.transform, new Vector2(20f, -144f), new Vector2(296f, 38f), "切换昼夜", () => _bootstrap?.ToggleDayNight(), _spIconTime);
                }
                CreateActionButton("CloseMenuBtn", _optionsMenuPanel.transform, new Vector2(20f, -190f), new Vector2(296f, 38f), "返回游戏", () =>
                {
                    _optionsMenuPanel.SetActive(false);
                    SoundManager.PlayMenu(false);
                });
                _optionsMenuPanel.SetActive(false);
                return;
            }
            CreateActionButton("ResetBtn", _optionsMenuPanel.transform, new Vector2(20f, -98f), new Vector2(142f, 38f), "重置教程", () =>
            {
                _bootstrap?.ResetToTutorial();
                _optionsMenuPanel.SetActive(false);
            }, _spIconReset);
            CreateActionButton("TouchBtn", _optionsMenuPanel.transform, new Vector2(174f, -98f), new Vector2(142f, 38f), "虚拟触控", ToggleTouchControls, _spIconTouch);
            CreateActionButton("TimeBtn", _optionsMenuPanel.transform, new Vector2(20f, -144f), new Vector2(142f, 38f), "切换昼夜", () => _bootstrap?.ToggleDayNight(), _spIconTime);
            CreateActionButton("PoolBtn", _optionsMenuPanel.transform, new Vector2(174f, -144f), new Vector2(142f, 38f), "生成测试区", () =>
            {
                _bootstrap?.BuildTestWaterPoolNearPlayer();
                _optionsMenuPanel.SetActive(false);
            }, _spIconPool);

            CreateActionButton("NewSmallBtn", _optionsMenuPanel.transform, new Vector2(20f, -196f), new Vector2(142f, 40f), "新建小世界", () =>
            {
                var cfg = WorldGenConfig.DefaultSmall;
                cfg.WorldName = "Terraria Small";
                cfg.SeedText = UnityEngine.Random.Range(100000, 999999999).ToString();
                cfg.Size = WorldSizePreset.Small4200;
                _bootstrap?.GenerateNewWorld(cfg);
                _optionsMenuPanel.SetActive(false);
            }, _spIconReset);
            CreateActionButton("NewMediumBtn", _optionsMenuPanel.transform, new Vector2(174f, -196f), new Vector2(142f, 40f), "新建中世界", () =>
            {
                var cfg = WorldGenConfig.DefaultSmall;
                cfg.WorldName = "Terraria Medium";
                cfg.SeedText = UnityEngine.Random.Range(100000, 999999999).ToString();
                cfg.Size = WorldSizePreset.Medium6400;
                _bootstrap?.GenerateNewWorld(cfg);
                _optionsMenuPanel.SetActive(false);
            }, _spIconReset);

            CreateActionButton("TestKitBtn", _optionsMenuPanel.transform, new Vector2(20f, -248f), new Vector2(142f, 38f), "发测试道具", () =>
            {
                _bootstrap?.GrantPhase6TestKitToPlayer();
                _optionsMenuPanel.SetActive(false);
            }, _spIconInventory);
            CreateActionButton("ClearEnemiesBtn", _optionsMenuPanel.transform, new Vector2(174f, -248f), new Vector2(142f, 38f), "清怪 (F10)", () =>
            {
                _bootstrap?.ClearAllEnemies();
                SoundManager.PlayMenu(true);
            });
            CreateActionButton("ToggleSpawnBtn", _optionsMenuPanel.transform, new Vector2(20f, -296f), new Vector2(142f, 38f), "刷怪：开 (F9)", () =>
            {
                _bootstrap?.ToggleEnemySpawn();
                RefreshEnemySpawnButtonLabel();
                SoundManager.PlayMenu(true);
            });
            _toggleSpawnBtnText = _optionsMenuPanel.transform.Find("ToggleSpawnBtn")?.GetComponentInChildren<Text>();
            CreateActionButton("BackTutBtn", _optionsMenuPanel.transform, new Vector2(174f, -296f), new Vector2(142f, 38f), "切回教程档", () =>
            {
                _bootstrap?.SwitchToSavedTutorial();
                _optionsMenuPanel.SetActive(false);
            }, _spIconReload);
            CreateActionButton("FullMapPreviewBtn", _optionsMenuPanel.transform, new Vector2(20f, -344f), new Vector2(142f, 38f), "全图地形预览(M)", () =>
            {
                _minimap?.OpenFullMapWithPreview();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("MinecartTestBtn", _optionsMenuPanel.transform, new Vector2(174f, -344f), new Vector2(142f, 38f), "矿车测试图", () =>
            {
                _bootstrap?.SwitchToMinecartTestWorld();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("PCVerifyTestBtn", _optionsMenuPanel.transform, new Vector2(20f, -392f), new Vector2(296f, 38f), "综合验收测试图 (重力/提示/PC控制)", () =>
            {
                _bootstrap?.SwitchToPCVerifyTestWorld();
                _optionsMenuPanel.SetActive(false);
            }, _spIconPool);
            CreateActionButton("SlimeRainTestBtn", _optionsMenuPanel.transform, new Vector2(20f, -440f), new Vector2(142f, 38f), "触发史莱姆雨", () =>
            {
                _bootstrap?.TriggerSlimeRainForTest();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("StonedTestBtn", _optionsMenuPanel.transform, new Vector2(174f, -440f), new Vector2(142f, 38f), "施加石化 (F12)", () =>
            {
                _bootstrap?.ApplyStonedBuffForTest();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("AutoSwingBtn", _optionsMenuPanel.transform, new Vector2(20f, -488f), new Vector2(142f, 38f), "自动挥舞：关", ToggleAutoSwing);
            _autoSwingBtnText = _optionsMenuPanel.transform.Find("AutoSwingBtn")?.GetComponentInChildren<Text>();
            RefreshAutoSwingButtonLabel();
            BuildInvincibilityButton(174f, -488f, 142f);
            CreateActionButton("CloseMenuBtn", _optionsMenuPanel.transform, new Vector2(20f, -536f), new Vector2(296f, 38f), "关闭设置菜单", () =>
            {
                _optionsMenuPanel.SetActive(false);
                SoundManager.PlayMenu(false);
            });

            _optionsMenuPanel.SetActive(false);
        }

        private void BuildInvincibilityButton(float x, float y, float width)
        {
            CreateActionButton("InvincibilityBtn", _optionsMenuPanel.transform, new Vector2(x, y), new Vector2(width, 38f), "无敌", () =>
            {
                _bootstrap.SetPlayerInvincibility(!_bootstrap.PlayerInvincibilityEnabled);
                SoundManager.PlayMenu(true);
            });
            _invincibilityButtonText = _optionsMenuPanel.transform.Find("InvincibilityBtn")?.GetComponentInChildren<Text>();
            RefreshInvincibilityButtonLabel();
        }

        internal void RefreshInvincibilityButtonLabel()
        {
            if (_invincibilityButtonText == null || _bootstrap == null) return;
            _invincibilityButtonText.text = _bootstrap.PlayerInvincibilityEnabled ? "无敌：开" : "无敌：关";
        }

        private void ToggleAutoSwing()
        {
            bool next = !TerrariaInput.ForceAutoSwing;
            TerrariaInput.ForceAutoSwing = next;
            PlayerPrefs.SetInt(AutoSwingPrefKey, next ? 1 : 0);
            PlayerPrefs.Save();
            RefreshAutoSwingButtonLabel();
            SoundManager.PlayMenu(true);
        }

        private void RefreshAutoSwingButtonLabel()
        {
            if (_autoSwingBtnText == null) return;
            _autoSwingBtnText.text = TerrariaInput.ForceAutoSwing ? "自动挥舞：开" : "自动挥舞：关";
        }

        private void RefreshEnemySpawnButtonLabel()
        {
            if (_toggleSpawnBtnText == null) return;
            bool on = _bootstrap == null || _bootstrap.IsEnemySpawnEnabled;
            _toggleSpawnBtnText.text = on ? "刷怪：开 (F9)" : "刷怪：关 (F9)";
        }
    }
}
