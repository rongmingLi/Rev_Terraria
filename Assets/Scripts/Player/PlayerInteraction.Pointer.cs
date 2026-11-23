using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TerrariaMod.Player
{
    public partial class PlayerInteraction
    {

        private void BuildGamepadCrosshair()
        {
            if (_gamepadCrosshairH != null) return;
            _gamepadCrosshairH = InteractionVisualPrefabs.CreateLine("GamepadCrosshair", transform, "GamepadCrosshairH");
            _gamepadCrosshairV = InteractionVisualPrefabs.CreateLine("GamepadCrosshair", transform, "GamepadCrosshairV");
        }

        private void UpdateGamepadCrosshairVisual(bool show, Vector3 worldPos)
        {
            if (_gamepadCrosshairH == null || _gamepadCrosshairV == null) return;
            _gamepadCrosshairH.enabled = show;
            _gamepadCrosshairV.enabled = show;
            if (!show) return;
            const float arm = 0.38f;
            float z = -0.35f;
            _gamepadCrosshairH.SetPosition(0, new Vector3(worldPos.x - arm, worldPos.y, z));
            _gamepadCrosshairH.SetPosition(1, new Vector3(worldPos.x + arm, worldPos.y, z));
            _gamepadCrosshairV.SetPosition(0, new Vector3(worldPos.x, worldPos.y - arm, z));
            _gamepadCrosshairV.SetPosition(1, new Vector3(worldPos.x, worldPos.y + arm, z));
        }

        private void ResolveEffectivePointer(bool focused, out bool pointerValid, out Vector3 screenPos, out Vector3 aimWorldPos)
        {
            var mode = TerrariaInput.ActiveMode;
            if (mode == ActiveInputMode.KeyboardMouse)
            {
                screenPos = TerrariaInput.MousePosition;
                pointerValid = focused && IsPointerInGameView(screenPos);
                aimWorldPos = pointerValid
                    ? _camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_camera.transform.position.z))
                    : (Vector3)(_player.Center + new Vector2(_player.Facing * 4f, 0f));
                UpdateGamepadCrosshairVisual(false, aimWorldPos);
                return;
            }

            pointerValid = focused;
            Vector2 aimAxis = TerrariaInput.AimAxis;
            if (!_virtualCursorInitialized)
            {
                _virtualCursorScreenPos = _camera.WorldToScreenPoint(new Vector3(_player.Center.x + _player.Facing * 3.5f, _player.Center.y, 0f));
                _virtualCursorInitialized = true;
            }

            bool radialMode = SmartCursorEnabled || TerrariaInput.HasVirtualAim;
            if (radialMode)
            {
                Vector2 dir = aimAxis.sqrMagnitude > 0.04f ? aimAxis.normalized : new Vector2(_player.Facing, 0f);
                float dist = TerrariaInput.HasVirtualAim ? Mathf.Lerp(2.2f, 5.2f, Mathf.Clamp01(aimAxis.magnitude)) : 4.2f;
                aimWorldPos = new Vector3(_player.Center.x + dir.x * dist, _player.Center.y + dir.y * dist, 0f);
                screenPos = _camera.WorldToScreenPoint(aimWorldPos);
                _virtualCursorScreenPos = screenPos;
                bool showReticle = (mode == ActiveInputMode.Gamepad && aimAxis.sqrMagnitude > 0.04f) ||
                                   (mode == ActiveInputMode.Touch && TerrariaInput.HasVirtualAim);
                UpdateGamepadCrosshairVisual(showReticle && !SmartCursorEnabled, aimWorldPos);
            }
            else
            {
                if (aimAxis.sqrMagnitude > 0.04f)
                {
                    _virtualCursorScreenPos += aimAxis * (720f * Time.deltaTime);
                    _virtualCursorScreenPos.x = Mathf.Clamp(_virtualCursorScreenPos.x, 8f, Mathf.Max(8f, Screen.width - 8f));
                    _virtualCursorScreenPos.y = Mathf.Clamp(_virtualCursorScreenPos.y, 8f, Mathf.Max(8f, Screen.height - 8f));
                }
                screenPos = _virtualCursorScreenPos;
                aimWorldPos = _camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_camera.transform.position.z));
                UpdateGamepadCrosshairVisual(mode == ActiveInputMode.Gamepad, aimWorldPos);
            }
        }

        private static bool IsPointerInGameView(Vector3 screenPos)
        {
            return screenPos.x >= 0f && screenPos.x <= Screen.width &&
                   screenPos.y >= 0f && screenPos.y <= Screen.height;
        }

        /// <summary>
        /// Vanilla Player.SmartSelectLookup (Shift AutoSelect):
        /// picks best Axe for hovered tree, best Pickaxe for hovered mineable block,
        /// or Torch/Glowstick when pointing at open/dark space.
        /// </summary>
        private void UpdateAutoSelect(Vector3 screen)
        {
            if (_inventory == null || _world == null || _camera == null || _player == null) return;
            Vector3 wp = _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z));
            int tx = WorldMap.WorldToTileX(wp.x);
            int ty = WorldMap.WorldToTileY(wp.y);
            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int pty = WorldMap.WorldToTileY(_player.Center.y);
            bool inReach = _world.InBounds(tx, ty) &&
                           Mathf.Abs(tx - ptx) <= tileReachX + 2 &&
                           Mathf.Abs(ty - pty) <= tileReachY + 2;

            bool targetActive = inReach && _world.IsActive(tx, ty);
            ushort tileType = targetActive ? _world.GetTileType(tx, ty) : (ushort)0;
            bool needAxe = targetActive && TileRules.IsAxeTile(tileType);
            bool needPick = targetActive && !needAxe && TileRules.CanKillTile(_world, tx, ty) && TileRules.IsSolid(_world, tx, ty);

            int bestIdx = -1;
            int bestScore = 0;

            if (needAxe)
            {
                for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                {
                    var s = _inventory.GetSlot(i);
                    if (s.IsEmpty) continue;
                    var d = _inventory.GetItemDef(s.itemId);
                    if (d != null && d.axe > bestScore) { bestScore = d.axe; bestIdx = i; }
                }
            }
            else if (needPick)
            {
                int req = TileRules.GetRequiredPickPower(tileType);
                for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                {
                    var s = _inventory.GetSlot(i);
                    if (s.IsEmpty) continue;
                    var d = _inventory.GetItemDef(s.itemId);
                    if (d != null && d.pick >= req && d.pick > bestScore) { bestScore = d.pick; bestIdx = i; }
                }
            }
            else
            {
                // Open space or out of reach -> prefer Torches (if dry), fallback to Glowsticks
                for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                {
                    var s = _inventory.GetSlot(i);
                    if (s.IsEmpty) continue;
                    var d = _inventory.GetItemDef(s.itemId);
                    if (d == null) continue;
                    if (d.createTile == TileID.Torches)
                    {
                        bestIdx = i;
                        break;
                    }
                    if (bestIdx < 0 && !string.IsNullOrEmpty(d.internalName) &&
                        d.internalName.IndexOf("Glowstick", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bestIdx = i;
                    }
                }
            }

            if (bestIdx >= 0)
                _inventory.BeginAutoSelect(bestIdx);
            else
                _inventory.EndAutoSelect();
        }

        private void UpdateCursor(bool pointerValid, Vector3 screen)
        {
            if (!pointerValid)
            {
                IsHoverInRange = false;
                if (_cursorBox != null)
                    _cursorBox.enabled = false;
                return;
            }

            Vector3 wp = _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z));

            int rawX = WorldMap.WorldToTileX(wp.x);
            int rawY = WorldMap.WorldToTileY(wp.y);

            Vector2 pc = _player.Center;
            int ptx = WorldMap.WorldToTileX(pc.x);
            int pty = WorldMap.WorldToTileY(pc.y);

            var def = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
            int boost = def != null ? def.tileBoost : 0;
            int rx = Mathf.Max(1, tileReachX + boost);
            int ry = Mathf.Max(1, tileReachY + boost);

            bool showSmartBox = false;
            if (SmartCursorEnabled && def != null && TryFindSmartCursorTarget(def, wp, pc, ptx, pty, rx, ry, out int smartX, out int smartY))
            {
                HoveredTileX = smartX;
                HoveredTileY = smartY;
                IsHoverInRange = true;
                showSmartBox = true;
            }
            else
            {
                HoveredTileX = rawX;
                HoveredTileY = rawY;
                IsHoverInRange =
                    _world.InBounds(rawX, rawY) &&
                    Mathf.Abs(rawX - ptx) <= rx &&
                    Mathf.Abs(rawY - pty) <= ry;
            }

            if (_cursorBox != null)
            {
                _cursorBox.enabled = showSmartBox;
                if (showSmartBox)
                {
                    float x0 = HoveredTileX;
                    float y0 = -HoveredTileY - 1f;
                    _cursorBox.SetPosition(0, new Vector3(x0, y0, -0.3f));
                    _cursorBox.SetPosition(1, new Vector3(x0 + 1f, y0, -0.3f));
                    _cursorBox.SetPosition(2, new Vector3(x0 + 1f, y0 + 1f, -0.3f));
                    _cursorBox.SetPosition(3, new Vector3(x0, y0 + 1f, -0.3f));

                    Color col = new Color(1f, 0.85f, 0.25f, 0.95f);
                    _cursorBox.startColor = col;
                    _cursorBox.endColor = col;
                }
            }
        }

        private bool TryFindSmartCursorTarget(
            ItemDefinition def, Vector3 wp, Vector2 playerCenter,
            int ptx, int pty, int rx, int ry,
            out int bestX, out int bestY)
        {
            bestX = 0;
            bestY = 0;

            bool wantPlace = touchModeOverride == InteractionToolMode.Place ||
                             (touchModeOverride == InteractionToolMode.Auto && (def.createTile >= 0 || def.createWall > 0) && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0);

            Vector2 dir = ((Vector2)wp - playerCenter);
            float dirLen = dir.magnitude;
            if (dirLen < 0.05f) dir = new Vector2(_player.Facing, 0f);
            else dir /= dirLen;

            int minX = Mathf.Max(0, ptx - rx);
            int maxX = Mathf.Min(_world.Width - 1, ptx + rx);
            int minY = Mathf.Max(0, pty - ry);
            int maxY = Mathf.Min(_world.Height - 1, pty + ry);

            float bestScore = float.MaxValue;
            bool found = false;

            if (!wantPlace && def.pick > 0)
            {
                bool horizontalTunnel = Mathf.Abs(dir.x) > 0.6f && Mathf.Abs(dir.y) < 0.55f;
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (!_world.IsActive(x, y)) continue;
                        ushort t = _world.GetTileType(x, y);
                        if (t == TileID.Trees || t == TileID.PalmTree) continue;
                        if (def.pick < TileRules.GetRequiredPickPower(t) || !TileRules.CanKillTile(_world, x, y)) continue;

                        float score = ScoreAlongRay(x, y, playerCenter, wp, dir);
                        if (score >= 1e6f) continue;
                        if (IsOreTile(t)) score -= 1.25f;
                        if (horizontalTunnel && y >= pty - 1 && y <= pty + 1) score -= 0.75f;
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (!wantPlace && def.axe > 0)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (!_world.IsActive(x, y)) continue;
                        ushort t = _world.GetTileType(x, y);
                        if (t != TileID.Trees && t != TileID.PalmTree) continue;
                        if (!TileRules.CanKillTile(_world, x, y)) continue;

                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (!wantPlace && def.hammer > 0)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (_world.GetWallType(x, y) == 0 || !HasOpenWallEdge(x, y)) continue;
                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (wantPlace && def.createTile >= 0)
            {
                ushort tileId = (ushort)def.createTile;
                if (tileId == TileID.ClosedDoor)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        for (int x = minX; x <= maxX; x++)
                        {
                            if (!TryResolveDoorPlacement(x, y, out int doorStartY)) continue;
                            float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(doorStartY + 1)) - (Vector2)wp);
                            if (score < bestScore) { bestScore = score; bestX = x; bestY = doorStartY + 1; found = true; }
                        }
                    }
                    return found;
                }

                if (TileRules.GetMultiTileSize(tileId, out _, out _, out _, out _))
                    return false;

                bool isTorch = tileId == TileID.Torches;
                bool isSolid = TileRules.IsSolidForFraming(tileId) && tileId != TileID.Platforms;
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        bool canReplace = _world.IsActive(x, y) && TileRules.IsCuttablePlant(_world.GetTileType(x, y));
                        if (_world.IsActive(x, y) && !canReplace) continue;
                        if (isTorch && !TileRules.IsWaterSafeTorchStyle(def.placeStyle) && _world.Liquid[_world.Index(x, y)] >= 32) continue;
                        if (isTorch ? !HasTorchAnchor(x, y) : (tileId == TileID.MinecartTrack ? !HasMinecartTrackAnchor(x, y) : !HasAnchorNeighbor(x, y))) continue;
                        if (isSolid && OverlapsPlayer(x, y)) continue;
                        if (isTorch && HasNearbyTorch(x, y, 5)) continue;

                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (wantPlace && def.createWall > 0)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (_world.GetWallType(x, y) == def.createWall || !HasAnchorNeighbor(x, y)) continue;
                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            return false;
        }

        private static float ScoreAlongRay(int tx, int ty, Vector2 origin, Vector3 wp, Vector2 dir)
        {
            Vector2 center = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
            Vector2 rel = center - origin;
            float proj = Vector2.Dot(rel, dir);
            if (proj < -0.25f) return 1e6f;
            float perp = Mathf.Abs(rel.x * dir.y - rel.y * dir.x);
            float mouseDist = Vector2.Distance(center, wp);
            return perp * 1.8f + proj * 0.45f + mouseDist * 0.35f;
        }

        private static bool IsOreTile(ushort t)
        {
            return t == TileID.Copper || t == TileID.Iron || t == TileID.Silver || t == TileID.Gold ||
                   t == TileID.Demonite || t == TileID.Crimtane || t == TileID.Meteorite;
        }

        private bool HasTorchAnchor(int tx, int ty)
        {
            return _world.GetWallType(tx, ty) > 0 ||
                   TileRules.IsSolid(_world, tx, ty + 1) ||
                   TileRules.IsSolid(_world, tx - 1, ty) ||
                   TileRules.IsSolid(_world, tx + 1, ty);
        }

        private bool HasNearbyTorch(int tx, int ty, int radius)
        {
            int x0 = Mathf.Max(0, tx - radius);
            int x1 = Mathf.Min(_world.Width - 1, tx + radius);
            int y0 = Mathf.Max(0, ty - radius);
            int y1 = Mathf.Min(_world.Height - 1, ty + radius);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (_world.IsActive(x, y) && _world.GetTileType(x, y) == TileID.Torches)
                        return true;
            return false;
        }

        private void BuildCursorIndicator()
        {
            if (_cursorBox != null) return;
            _cursorBox = InteractionVisualPrefabs.CreateLine("TileCursorBox", transform, "TileCursorBox");
        }
    }
}
