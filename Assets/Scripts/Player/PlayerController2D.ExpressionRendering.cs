using System.Collections.Generic;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private readonly PlayerEyeState _eyeState = new PlayerEyeState();
        private readonly List<Sprite> _eyelidFrames = new List<Sprite>();
        private SpriteRenderer _eyelidSr;

        private void BuildExpressionVisuals()
        {
            if (_eyelidSr != null || _riderRoot == null) return;
            _eyelidSr = CreateLayerRenderer("Eyelids", _riderRoot, 28);
            SliceVerticalFrames(LoadExtraPlayerTexture("Player_0_15"), _eyelidFrames);
            _eyelidSr.enabled = false;
        }

        private void TickExpressionState(bool sleeping, bool harshWeather = false)
        {
            bool lowLife = _saveData != null && _saveData.StatLife * 4 <= Mathf.Max(1, _saveData.StatLifeMax);
            _eyeState.Tick(sleeping, lowLife, HasBuff(BuffID.Darkness) || HasBuff(BuffID.Blackout),
                HasBuff(BuffID.Tipsy), HasBuff(BuffID.Poisoned) || HasBuff(BuffID.Venom), harshWeather);
        }

        private void BlinkOnHurt() => _eyeState.BlinkOnHurt();

        private void ResetExpressionVisuals()
        {
            _eyeState.Reset();
            if (_eyelidSr != null) _eyelidSr.enabled = false;
        }

        private void ApplyExpressionVisuals(int bodyRow, int legRow)
        {
            BuildExpressionVisuals();
            if (_eyelidSr != null)
            {
                bool bob = (bodyRow >= 7 && bodyRow <= 9) || (bodyRow >= 14 && bodyRow <= 16);
                _eyelidSr.transform.localPosition = new Vector3(0f, bob ? 2f / 16f : 0f, 0f);
                _eyelidSr.color = _headSr != null ? _headSr.color : Color.white;
                _eyelidSr.enabled = !IsDead && !IsStoned && _eyelidFrames.Count > _eyeState.Frame;
                SetListFrame(_eyelidSr, _eyelidFrames, _eyeState.Frame);
            }
            ApplyTransformationVisuals(bodyRow, legRow);
        }

        // PlayerFrame sets (head, body, legs) to (38,21,20) / (39,22,21).
        private void ApplyTransformationVisuals(int bodyRow, int legRow)
        {
            bool shell = HasVisualAccessory(ItemID.NeptunesShell, ItemID.MoonShell, ItemID.CelestialShell);
            bool moon = HasVisualAccessory(ItemID.MoonCharm, ItemID.MoonShell, ItemID.CelestialShell);
            bool fish = HasBuff(BuffID.Merfolk) || (shell && (IsWet || IsInHoney) && !IsInLava && !IsInShimmer);
            bool wolf = !fish && (HasBuff(BuffID.Werewolf) || (moon && _world != null && !_world.DayTime));
            if (IsStoned || (!fish && !wolf)) return;
            int headSlot = fish ? 39 : 38;
            int bodySlot = fish ? 22 : 21;
            int legSlot = fish ? 21 : 20;
            var head = GetOrLoadArmorHeadFrames(headSlot);
            var legs = GetOrLoadArmorLegsFrames(legSlot);
            var armor = GetBodyArmorGrid(bodySlot);
            if (head == null || head.Count == 0 || legs == null || legs.Count == 0 || armor == null) return;
            _armorHeadSr.enabled = true;
            _armorHeadSr.color = Color.white;
            SetListFrame(_armorHeadSr, head, bodyRow);
            _armorLegsSr.enabled = true;
            _armorLegsSr.color = Color.white;
            SetListFrame(_armorLegsSr, legs, legRow);
            if (_hairSr != null) _hairSr.enabled = false;
            if (_eyelidSr != null) _eyelidSr.enabled = false;
            if (fish && _wingsSr != null) _wingsSr.enabled = false;
            _headSr.enabled = _eyeWhiteSr.enabled = _eyeIrisSr.enabled = false;
            PlayerAnimationState.CompositeFrame(bodyRow, out int col, out int front, out int back);
            int backCol = col;
            ReadCompositeFrame(_frontArmSkinSr, ref col, ref front);
            ReadCompositeFrame(_backHandSr, ref backCol, ref back);
            AssignComposite(_bodyShirtSr, armor, bodyRow == 5 ? 1 : 0, 0, Color.white);
            AssignComposite(_backShirtSr, armor, backCol, back, Color.white);
            AssignComposite(_frontHandSr, armor, col, front, Color.white);
            AssignComposite(_backShoulderShirtSr, armor, 1, 1, Color.white);
            AssignComposite(_frontShoulderShirtSr, armor, 0, 1, Color.white);
            _underTorsoSr.enabled = _frontSleeveSr.enabled = _backSleeveSr.enabled = false;
            _frontArmPatchSr.enabled = _frontShoulderPatchSr.enabled = _frontShoulderUnderSr.enabled = false;
            if (_frontArmHandSkinSr != null) _frontArmHandSkinSr.enabled = false;
        }

        private static void ReadCompositeFrame(SpriteRenderer renderer, ref int column, ref int row)
        {
            if (renderer == null || renderer.sprite == null) return;
            Sprite sprite = renderer.sprite;
            column = Mathf.RoundToInt(sprite.rect.x / 40f);
            row = Mathf.RoundToInt((sprite.texture.height - sprite.rect.y - sprite.rect.height) / 56f);
        }

        private bool HasVisualAccessory(int one, int two, int three)
        {
            if (_inventory == null) return false;
            for (int i = 3; i < InventoryModel.EquipSlotCount; i++)
            {
                int id = _inventory.GetEquipSlot(i).itemId;
                if (id == one || id == two || id == three) return true;
            }
            return false;
        }
    }
}
