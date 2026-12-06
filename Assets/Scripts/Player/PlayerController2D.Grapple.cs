using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {

        public bool HasAnyGrapple() => TryFindQuickGrappleItem(out _);

        public bool TryFindQuickGrappleItem(out int itemId)
        {
            itemId = 0;
            if (_inventory == null) return false;
            // 1:1 QuickGrapple_GetItemToUse: equip slots first, then main inventory
            for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
            {
                int id = _inventory.GetEquipSlot(i).itemId;
                if (IsGrappleItem(id)) { itemId = id; return true; }
            }
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                int id = _inventory.GetSlot(i).itemId;
                if (IsGrappleItem(id)) { itemId = id; return true; }
            }
            return false;
        }

        public static bool IsGrappleItem(int id)
        {
            switch (id)
            {
                case ItemID.GrapplingHook:
                case ItemID.IvyWhip:
                case ItemID.DualHook:
                case ItemID.WebSlinger:
                case ItemID.AmethystHook:
                case ItemID.TopazHook:
                case ItemID.SapphireHook:
                case ItemID.EmeraldHook:
                case ItemID.RubyHook:
                case ItemID.DiamondHook:
                case ItemID.BatHook:
                case ItemID.SpookyHook:
                case ItemID.CandyCaneHook:
                case ItemID.ChristmasHook:
                case ItemID.FishHook:
                case ItemID.SlimeHook:
                case ItemID.AntiGravityHook:
                case ItemID.TendonHook:
                case ItemID.ThornHook:
                case ItemID.IlluminantHook:
                case ItemID.WormHook:
                case ItemID.LunarHook:
                case ItemID.StaticHook:
                case ItemID.AmberHook:
                case ItemID.SquirrelHook:
                case ItemID.QueenSlimeHook:
                    return true;
                default:
                    return false;
            }
        }

        private static void GetGrappleProfile(
            int itemId, out float rangeTiles, out float shootSpeed, out float pullSpeed, out float retractSpeed, out int projId)
        {
            // 1:1 vanilla AI_007_GrapplingHooks & GrapplePullSpeed constants (px / 16 = tiles, px/tick * 3.75 = tiles/s)
            switch (itemId)
            {
                case ItemID.AmethystHook:    rangeTiles = 18.75f; shootSpeed = 37.5f;  pullSpeed = 43f;   retractSpeed = 46f; projId = 230; break;
                case ItemID.SquirrelHook:    rangeTiles = 18.75f; shootSpeed = 43.1f;  pullSpeed = 43f;   retractSpeed = 46f; projId = 865; break;
                case ItemID.SlimeHook:       rangeTiles = 18.75f; shootSpeed = 45f;    pullSpeed = 45f;   retractSpeed = 48f; projId = 396; break;
                case ItemID.TopazHook:       rangeTiles = 20.625f;shootSpeed = 41.25f; pullSpeed = 46f;   retractSpeed = 50f; projId = 231; break;
                case ItemID.WebSlinger:      rangeTiles = 22.6f;  shootSpeed = 45f;    pullSpeed = 45f;   retractSpeed = 52f; projId = 256; break;
                case ItemID.SapphireHook:    rangeTiles = 22.5f;  shootSpeed = 45f;    pullSpeed = 48f;   retractSpeed = 52f; projId = 232; break;
                case ItemID.AmberHook:       rangeTiles = 23.75f; shootSpeed = 47f;    pullSpeed = 48f;   retractSpeed = 52f; projId = 735; break;
                case ItemID.EmeraldHook:     rangeTiles = 24.375f;shootSpeed = 48.75f; pullSpeed = 50f;   retractSpeed = 54f; projId = 233; break;
                case ItemID.FishHook:        rangeTiles = 25f;    shootSpeed = 52.5f;  pullSpeed = 50f;   retractSpeed = 56f; projId = 372; break;
                case ItemID.IvyWhip:         rangeTiles = 25f;    shootSpeed = 48.75f; pullSpeed = 49f;   retractSpeed = 55f; projId = 32;  break;
                case ItemID.RubyHook:        rangeTiles = 26.25f; shootSpeed = 52.5f;  pullSpeed = 52f;   retractSpeed = 56f; projId = 234; break;
                case ItemID.DiamondHook:     rangeTiles = 28.125f;shootSpeed = 56.25f; pullSpeed = 54f;   retractSpeed = 58f; projId = 235; break;
                case ItemID.DualHook:        rangeTiles = 27.5f;  shootSpeed = 52.5f;  pullSpeed = 54f;   retractSpeed = 60f; projId = 73;  break;
                case ItemID.TendonHook:
                case ItemID.ThornHook:
                case ItemID.IlluminantHook:
                case ItemID.WormHook:        rangeTiles = 30f;    shootSpeed = 58f;    pullSpeed = 56f;   retractSpeed = 62f; projId = 486; break;
                case ItemID.BatHook:         rangeTiles = 31.25f; shootSpeed = 60f;    pullSpeed = 58f;   retractSpeed = 64f; projId = 315; break;
                case ItemID.CandyCaneHook:   rangeTiles = 25f;    shootSpeed = 56.25f; pullSpeed = 56f;   retractSpeed = 60f; projId = 331; break;
                case ItemID.ChristmasHook:   rangeTiles = 31.25f; shootSpeed = 60f;    pullSpeed = 58f;   retractSpeed = 64f; projId = 332; break;
                case ItemID.SpookyHook:      rangeTiles = 34.375f;shootSpeed = 60f;    pullSpeed = 58f;   retractSpeed = 64f; projId = 322; break;
                case ItemID.QueenSlimeHook:  rangeTiles = 30f;    shootSpeed = 62f;    pullSpeed = 60f;   retractSpeed = 64f; projId = 898; break;
                case ItemID.AntiGravityHook: rangeTiles = 31.25f; shootSpeed = 60f;    pullSpeed = 60f;   retractSpeed = 64f; projId = 446; break;
                case ItemID.StaticHook:      rangeTiles = 37.5f;  shootSpeed = 60f;    pullSpeed = 56f;   retractSpeed = 64f; projId = 652; break;
                case ItemID.LunarHook:       rangeTiles = 34.375f;shootSpeed = 67.5f;  pullSpeed = 64f;   retractSpeed = 68f; projId = 646; break;
                default:                     rangeTiles = 18.75f; shootSpeed = 43.125f;pullSpeed = 41.25f;retractSpeed = 45f; projId = 13;  break;
            }
        }

        public void FireGrapple(Vector2 targetWorld, int explicitItemId = 0)
        {
            int itemId = explicitItemId;
            if (itemId <= 0 || !IsGrappleItem(itemId))
            {
                if (!TryFindQuickGrappleItem(out itemId))
                    return;
            }
            ExitFurnitureAndRopePose();

            // 1:1 QuickGrapple: dismount non-minecart mounts on grapple fire; shooting while in minecart is allowed
            if (IsMounted)
                DismountMountOnly();

            if (_grappleState != 0)
                ReleaseGrapple();

            GetGrappleProfile(itemId, out _grappleMaxRange, out float shootSpeed, out _grapplePullSpeed, out _grappleRetractSpeed, out _grappleProjId);

            Vector2 dir = targetWorld - Center;
            if (dir.sqrMagnitude < 0.04f) dir = new Vector2(_facing, 0.5f);
            dir.Normalize();

            _grappleDir = dir;
            _grapplePos = Center;
            _grappleVel = dir * shootSpeed;
            _grappleState = 1;
            _grappleLatchedTileX = int.MinValue;
            _grappleLatchedTileY = int.MinValue;
            if (Mathf.Abs(dir.x) > 0.1f)
                _facing = dir.x > 0f ? 1 : -1;
            EnsureGrappleRenderers();
            UpdateGrappleHookSprite();
            SoundManager.PlaySwing();
        }

        public void ReleaseGrapple()
        {
            _grappleState = 0;
            _grappleLatchedTileX = int.MinValue;
            _grappleLatchedTileY = int.MinValue;
            for (int i = 0; i < _grappleChainLinks.Count; i++)
            {
                if (_grappleChainLinks[i] != null)
                    _grappleChainLinks[i].enabled = false;
            }
            if (_grappleHookSr != null)
                _grappleHookSr.enabled = false;
        }

        private bool CanTileBeLatchedOnTo(int tx, int ty)
        {
            if (_world == null || !_world.InBounds(tx, ty) || !_world.IsActive(tx, ty))
                return false;
            return MinecartSystem.IsTrack(_world, tx, ty) || TileRules.IsSolid(_world, tx, ty);
        }

        private Texture2D LoadProjectileTexture(string key)
        {
            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Projectile/{key}.png");
#endif
            return tex;
        }

        private void EnsureGrappleRenderers()
        {
            if (_grappleChainRoot == null)
            {
                var go = new GameObject("GrappleChainRoot");
                go.transform.SetParent(transform, false);
                _grappleChainRoot = go.transform;
            }

            if (_grappleChainSprite == null)
            {
                Texture2D chainTex = LoadProjectileTexture("Chain");
                if (chainTex != null)
                    _grappleChainSprite = _runtimeSprites.GetOrCreate(chainTex, new Rect(0, 0, chainTex.width, chainTex.height), new Vector2(0.5f, 0.5f), 16f);
            }

            if (_grappleHookSr == null)
            {
                var hookGo = new GameObject("GrappleHookHead");
                hookGo.transform.SetParent(transform, false);
                _grappleHookSr = hookGo.AddComponent<SpriteRenderer>();
                _grappleHookSr.sortingOrder = 25;
                UpdateGrappleHookSprite();
            }
        }

        private void UpdateGrappleHookSprite()
        {
            if (_grappleHookSr == null) return;
            Texture2D tex = LoadProjectileTexture($"Projectile_{_grappleProjId}") ?? LoadProjectileTexture("Projectile_13");
            if (tex != null)
            {
                _grappleHookSr.sprite = _runtimeSprites.GetOrCreate(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 16f);
            }
        }

        private SpriteRenderer GetOrCreateChainLink(int index)
        {
            while (_grappleChainLinks.Count <= index)
            {
                var linkGo = new GameObject($"ChainLink_{_grappleChainLinks.Count}");
                linkGo.transform.SetParent(_grappleChainRoot, false);
                var sr = linkGo.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 12;
                sr.sprite = _grappleChainSprite;
                sr.enabled = false;
                _grappleChainLinks.Add(sr);
            }
            var link = _grappleChainLinks[index];
            if (link.sprite == null && _grappleChainSprite != null)
                link.sprite = _grappleChainSprite;
            return link;
        }

        private void UpdateGrapple(float dt)
        {
            if (_grappleState == 0) return;

            if (_grappleState == 1)
            {
                // Sub-step ray scan so high-speed hook cannot tunnel past 1-tile tracks or walls
                Vector2 delta = _grappleVel * dt;
                float moveLen = delta.magnitude;
                int steps = Mathf.Max(1, Mathf.CeilToInt(moveLen / 0.2f));
                Vector2 step = delta / steps;
                bool latched = false;

                for (int s = 0; s < steps; s++)
                {
                    _grapplePos += step;
                    int tx = WorldMap.WorldToTileX(_grapplePos.x);
                    int ty = WorldMap.WorldToTileY(_grapplePos.y);
                    if (DungeonHabitat.TryBreakCrackedBrick(_world, tx, ty))
                    {
                        _grappleState = 3;
                        break;
                    }
                    if (CanTileBeLatchedOnTo(tx, ty))
                    {
                        _grappleState = 2;
                        _grappleLatchedTileX = tx;
                        _grappleLatchedTileY = ty;
                        if (MinecartSystem.IsTrack(_world, tx, ty))
                        {
                            MinecartSystem.ComputeTrackSurfaceY(_world, tx, ty, _grapplePos.x, out float trackY, out _, out _, out _);
                            _grapplePos = new Vector2(Mathf.Clamp(_grapplePos.x, tx + 0.1f, tx + 0.9f), trackY);
                        }
                        SoundManager.PlayDig(true);
                        latched = true;
                        break;
                    }
                    if (Vector2.Distance(Center, _grapplePos) >= _grappleMaxRange)
                    {
                        _grapplePos = Center + (_grapplePos - Center).normalized * _grappleMaxRange;
                        _grappleState = 3; // 1:1 Retract back to player
                        break;
                    }
                }

                if (!latched && _grappleState == 1 && Vector2.Distance(Center, _grapplePos) >= _grappleMaxRange)
                    _grappleState = 3;
            }
            else if (_grappleState == 2)
            {
                if (!CanTileBeLatchedOnTo(_grappleLatchedTileX, _grappleLatchedTileY) ||
                    Vector2.Distance(Center, _grapplePos) > _grappleMaxRange + 6f)
                {
                    _grappleState = 3;
                }
            }
            else if (_grappleState == 3)
            {
                Vector2 toPlayer = Center - _grapplePos;
                float dist = toPlayer.magnitude;
                float stepDist = _grappleRetractSpeed * dt;
                if (dist <= stepDist + 0.95f)
                {
                    ReleaseGrapple();
                    return;
                }
                _grapplePos += (toPlayer / dist) * stepDist;
                _grappleDir = (_grapplePos - Center).normalized;
            }

            EnsureGrappleRenderers();
            Vector2 c = Center;
            Vector2 span = _grapplePos - c;
            float spanLen = span.magnitude;
            int linkCount = 0;
            if (spanLen > 0.15f && _grappleChainSprite != null)
            {
                Vector2 dir = span / spanLen;
                float chainAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                Quaternion rot = Quaternion.Euler(0f, 0f, chainAngle);
                const float linkSpacing = 0.625f; // 10px per chain link (Chain.png is 12x12)
                for (float d = 0.35f; d < spanLen - 0.15f; d += linkSpacing)
                {
                    Vector2 pos = c + dir * d;
                    var sr = GetOrCreateChainLink(linkCount++);
                    sr.enabled = true;
                    sr.transform.position = new Vector3(pos.x, pos.y, -0.08f);
                    sr.transform.rotation = rot;
                }
            }
            for (int i = linkCount; i < _grappleChainLinks.Count; i++)
            {
                if (_grappleChainLinks[i] != null)
                    _grappleChainLinks[i].enabled = false;
            }

            if (_grappleHookSr != null)
            {
                _grappleHookSr.enabled = _grappleHookSr.sprite != null;
                _grappleHookSr.transform.position = new Vector3(_grapplePos.x, _grapplePos.y, -0.09f);
                float angleDeg = Mathf.Atan2(_grappleDir.y, _grappleDir.x) * Mathf.Rad2Deg - 90f;
                _grappleHookSr.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            }
        }
    }
}
