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

        public void ShowToast(string message, float seconds = 2.5f)
        {
            if (_toastLabel == null) return;
            _toastLabel.text = message;
            _toastLabel.gameObject.SetActive(true);
            _toastTimer = seconds;
        }

        public void ShowVanillaAnnouncement(string message, float seconds = 6.0f)
        {
            AddVanillaMessage(message, VanillaChatColors.WorldEvent, seconds);
        }

        /// <summary>
        /// Vanilla Main.NewText / RemadeChatMonitor bottom-left stacked colored status feed.
        /// </summary>
        public void AddVanillaMessage(string message, Color color, float duration = 10.0f)
        {
            if (string.IsNullOrEmpty(message)) return;
            _chatEntries.Insert(0, new ChatLineEntry
            {
                Text = message,
                BaseColor = color,
                Remaining = Mathf.Max(2f, duration)
            });
            while (_chatEntries.Count > MaxVanillaChatLines)
                _chatEntries.RemoveAt(_chatEntries.Count - 1);
            RefreshVanillaChatVisuals();
        }

        private void UpdateVanillaChatLines(float dt)
        {
            if (_chatEntries.Count == 0) return;
            for (int i = _chatEntries.Count - 1; i >= 0; i--)
            {
                var entry = _chatEntries[i];
                entry.Remaining -= dt;
                if (entry.Remaining <= 0f)
                    _chatEntries.RemoveAt(i);
                else
                    _chatEntries[i] = entry;
            }
            RefreshVanillaChatVisuals();
        }

        private void RefreshVanillaChatVisuals()
        {
            for (int i = 0; i < MaxVanillaChatLines; i++)
            {
                var lbl = _chatSlotLabels[i];
                if (lbl == null) continue;
                if (i < _chatEntries.Count)
                {
                    var e = _chatEntries[i];
                    lbl.gameObject.SetActive(true);
                    lbl.text = e.Text;
                    Color c = e.BaseColor;
                    c.a = e.Remaining < 1.5f ? Mathf.Clamp01(e.Remaining / 1.5f) : 1f;
                    lbl.color = c;
                }
                else if (lbl.gameObject.activeSelf)
                {
                    lbl.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateDeathOverlay()
        {
            if (_deathOverlayPanel == null) return;
            bool dead = _player != null && _player.IsDead;
            if (!dead)
            {
                if (_deathOverlayPanel.activeSelf)
                    _deathOverlayPanel.SetActive(false);
                return;
            }
            if (!_deathOverlayPanel.activeSelf)
                _deathOverlayPanel.SetActive(true);
            if (_deathTitleText != null)
                _deathTitleText.text = VanillaLocalization.GetYouWereSlainText();
            if (_deathReasonText != null)
                _deathReasonText.text = _player.LastDeathMessage;
            if (_deathRespawnText != null)
            {
                int sec = Mathf.Max(1, Mathf.CeilToInt(_player.RespawnTimer));
                _deathRespawnText.text = sec.ToString();
            }
        }

        private void UpdateStatusText()
        {
            if (_statusLabel == null || _bootstrap == null) return;
            var world = _bootstrap.ActiveWorld;
            int tx = _player != null ? World.WorldMap.WorldToTileX(_player.Center.x) : 0;
            int ty = _player != null ? World.WorldMap.WorldToTileY(_player.Center.y) : 0;

            // Row 1: Watch (GameUI.TimeAtMorning / TimePastMorning + 12h clock)
            int clockKey = WorldLighting.GetVanillaClockMinuteKey(world);
            if (clockKey != _lastClockMinuteKey)
            {
                _lastClockMinuteKey = clockKey;
                _statusLabel.text = WorldLighting.FormatVanillaClock(world);
            }

            // Row 2: Compass (1 tile = 2 ft from world center; CompassEast / CompassWest / CompassCenter)
            if (_infoCoordLabel != null)
            {
                int centerX = world != null ? world.Width / 2 : tx;
                int dxFeet = (tx - centerX) * 2;
                if (dxFeet != _lastCoordDxFeet)
                {
                    _lastCoordDxFeet = dxFeet;
                    if (dxFeet == 0)
                        _infoCoordLabel.text = "中心";
                    else if (dxFeet > 0)
                        _infoCoordLabel.text = $"{dxFeet}英尺 东";
                    else
                        _infoCoordLabel.text = $"{-dxFeet}英尺 西";
                }
            }

            // Row 3: Biome + Vanilla Depth Meter (地上 / 水平面 / 地下 + 群系)
            if (_infoBiomeLabel != null)
            {
                int surfY = world != null ? (int)world.SurfaceLayer : ty;
                int dyFeet = (surfY - ty) * 2;
                string loc = _bootstrap.ActiveMetrics != null ? _bootstrap.ActiveMetrics.FormatLocation() : "森林 · 地表";
                bool bloodActive = WorldEventManager.Instance != null && WorldEventManager.Instance.IsBloodMoon && world != null && !world.DayTime;
                if (dyFeet != _lastBiomeDyFeet || bloodActive != _lastBiomeBlood || !ReferenceEquals(loc, _lastBiomeLoc))
                {
                    _lastBiomeDyFeet = dyFeet;
                    _lastBiomeBlood = bloodActive;
                    _lastBiomeLoc = loc;
                    string depthStr = dyFeet == 0
                        ? "水平面"
                        : (dyFeet > 0 ? $"{dyFeet}英尺 地面上" : $"{-dyFeet}英尺 地面下");
                    _infoBiomeLabel.text = bloodActive ? $"{depthStr} · {loc} · 血月" : $"{depthStr} · {loc}";
                }
            }

            // Vanilla Buff / Debuff Bar (Main.DrawInterface_26_Buffs): 11 icons per row below Hotbar
            UpdateBuffBar();

            // Dynamic vertical stacking for boundary cases (20 hearts = 2 rows, 20 mana stars = 2 cols, minimap toggle)
            int heartRows = _resourceTooltip != null ? _resourceTooltip.ActiveHeartRows : 1;
            float heartsBottomY = heartRows > 1 ? -68f : -44f;
            _minimap?.SetMinimapTopY(heartsBottomY - 4f);

            float infoTopY = (_minimap != null && _minimap.IsMinimapVisible)
                ? (_minimap.MinimapBottomY - 4f)
                : (heartsBottomY - 4f);
            if (_infoRootRt != null && Mathf.Abs(_infoRootRt.anchoredPosition.y - infoTopY) > 0.5f)
                _infoRootRt.anchoredPosition = new Vector2(-56f, infoTopY);

            float equipTopY = infoTopY - 60f;
            if (_equipPanelRt != null && Mathf.Abs(_equipPanelRt.anchoredPosition.y - equipTopY) > 0.5f)
                _equipPanelRt.anchoredPosition = new Vector2(-56f, equipTopY);
        }

        private void UpdateBuffBar()
        {
            if (_buffBarRt == null || _player == null) return;
            Vector2 targetPos = _bagOpen ? new Vector2(588f, -20f) : new Vector2(24f, -82f);
            if (Vector2.Distance(_buffBarRt.anchoredPosition, targetPos) > 0.5f)
                _buffBarRt.anchoredPosition = targetPos;

            for (int i = 0; i < PlayerController2D.MaxBuffs; i++)
            {
                if (_buffSlotGo[i] == null) continue;
                int bt = _player.BuffType[i];
                float sec = _player.BuffTime[i];
                bool active = bt > 0 && sec > 0f;
                if (_buffSlotGo[i].activeSelf != active)
                    _buffSlotGo[i].SetActive(active);
                if (!active) continue;

                Sprite sp = GetBuffSprite(bt);
                _buffSlotIcon[i].sprite = sp;
                _buffSlotIcon[i].enabled = sp != null;

                if (PlayerController2D.IsBuffNoTimeDisplay(bt))
                {
                    if (_lastBuffDisplayKey[i] != 0)
                    {
                        _lastBuffDisplayKey[i] = 0;
                        _buffSlotText[i].text = string.Empty;
                    }
                }
                else
                {
                    int ceilSec = Mathf.CeilToInt(sec);
                    int displayKey = ceilSec >= 60 ? -(ceilSec / 60) : ceilSec;
                    if (displayKey != _lastBuffDisplayKey[i])
                    {
                        _lastBuffDisplayKey[i] = displayKey;
                        _buffSlotText[i].text = ceilSec >= 60 ? $"{ceilSec / 60} m" : $"{ceilSec} s";
                    }
                }
            }
        }

        private Sprite GetBuffSprite(int buffType)
        {
            if (_buffSpriteCache.TryGetValue(buffType, out var cached))
                return cached;
            string key = $"Buff_{buffType}";
            string path = $"Assets/Sprites/Buff/{key}.png";
            Sprite sp = _spriteAssets.LoadSpriteAsset(_catalog, key, path);
            _buffSpriteCache[buffType] = sp;
            return sp;
        }

        private void BuildBossBar(Transform canvasRoot)
        {
            _bossBarPanel = CreatePanel("BossBarPanel", canvasRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 32f), new Vector2(420f, 36f), SlateDark);
            var fillGo = new GameObject("BossHpFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(_bossBarPanel.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(1f, 1f);
            fillRt.offsetMin = new Vector2(6f, 6f);
            fillRt.offsetMax = new Vector2(-6f, -6f);
            _bossBarFill = fillGo.GetComponent<Image>();
            _bossBarFill.color = new Color(0.78f, 0.16f, 0.22f, 0.96f);

            _bossBarText = CreateText("BossBarText", _bossBarPanel.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, 13, TextPrimary, TextAnchor.MiddleCenter);
            _bossBarText.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            _bossBarText.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            _bossBarPanel.SetActive(false);
        }

        private void UpdateBossBar()
        {
            if (_bossBarPanel == null) return;
            var boss = EnemyEntity.ActiveBoss;
            if (boss != null && boss.IsAlive)
            {
                if (!_hadActiveBoss)
                {
                    _hadActiveBoss = true;
                    AddVanillaMessage(VanillaLocalization.FormatBossAwoken(boss.DisplayName), VanillaChatColors.BossOrInvasion, 10f);
                }
                _bossBarPanel.SetActive(true);
                float ratio = Mathf.Clamp01(boss.Hp / (float)Mathf.Max(1, boss.MaxHp));
                if (_bossBarFill != null)
                {
                    var rt = _bossBarFill.rectTransform;
                    rt.anchorMax = new Vector2(ratio, 1f);
                }
                if (_bossBarText != null) _bossBarText.text = $"{boss.DisplayName}  {boss.Hp} / {boss.MaxHp}";
            }
            else
            {
                if (_hadActiveBoss)
                {
                    _hadActiveBoss = false;
                    if (EnemyEntity.LastEndedBossDefeated)
                    {
                        string bName = !string.IsNullOrEmpty(EnemyEntity.LastEndedBossName) ? EnemyEntity.LastEndedBossName : "Boss";
                        AddVanillaMessage(VanillaLocalization.FormatBossDefeated(bName), VanillaChatColors.BossOrInvasion, 10f);
                    }
                }
                if (_bossBarPanel.activeSelf)
                    _bossBarPanel.SetActive(false);
            }
        }

        private void BuildInvasionBar(Transform canvasRoot)
        {
            // Place top-center below Toast banner so it never blocks Settings button or Equip/Vanity/Dye columns
            _invasionBarPanel = CreatePanel("InvasionBarPanel", canvasRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(290f, 34f), SlateDark);
            var fillGo = new GameObject("InvasionFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(_invasionBarPanel.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(4f, 4f);
            fillRt.offsetMax = new Vector2(-4f, -4f);
            _invasionBarFill = fillGo.GetComponent<Image>();
            _invasionBarFill.color = new Color(0.24f, 0.56f, 0.88f, 0.92f);

            _invasionBarText = CreateText("InvasionText", _invasionBarPanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 12, TextPrimary, TextAnchor.MiddleCenter);
            _invasionBarText.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            _invasionBarText.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            _invasionBarPanel.SetActive(false);
        }

        private void UpdateInvasionBar()
        {
            if (_invasionBarPanel == null) return;
            var ev = WorldEventManager.Instance;
            if (ev != null && ev.IsGoblinArmy)
            {
                _invasionBarPanel.SetActive(true);
                if (_invasionBarFill != null)
                {
                    _invasionBarFill.color = new Color(0.28f, 0.62f, 0.36f, 0.92f);
                    _invasionBarFill.rectTransform.anchorMax = new Vector2(ev.InvasionProgress, 1f);
                }
                if (_invasionBarText != null)
                    _invasionBarText.text = $"哥布林军队 {Mathf.RoundToInt(ev.InvasionProgress * 100f)}%（{ev.InvasionKills}/{ev.InvasionSize}）";
            }
            else if (ev != null && ev.IsSlimeRain)
            {
                _invasionBarPanel.SetActive(true);
                float ratio = Mathf.Clamp01(ev.SlimeRainKills / (float)WorldEventManager.SlimeRainBossThreshold);
                if (_invasionBarFill != null)
                {
                    _invasionBarFill.color = new Color(0.24f, 0.56f, 0.92f, 0.92f);
                    _invasionBarFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
                }
                if (_invasionBarText != null)
                    _invasionBarText.text = $"史莱姆雨 {ev.SlimeRainKills}/{WorldEventManager.SlimeRainBossThreshold}";
            }
            else if (_invasionBarPanel.activeSelf)
            {
                _invasionBarPanel.SetActive(false);
            }
        }
    }
}
