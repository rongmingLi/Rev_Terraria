using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class TownNpcEntity
    {
        private int _townLife = 250;
        private float _townLavaHitAfter;
        private float _townFireUntil;
        private float _townFireTickAfter;
        private int _townLiquidContacts;
        private int _townBreath = 200;
        private float _townBreathAccum;
        private int _townBubbleStep;
        private static readonly Color TownShimmerTint = new Color(0.82f, 0.72f, 1f);
        public bool IsShimmered { get; private set; }

        internal bool BelongsToWorld(WorldMap world) => _world == world && _townLife > 0;

        internal bool CanBeGuideDollCollateral(WorldMap world) => BelongsToWorld(world) &&
            NpcId is not (NPCID.Guide or NPCID.OldMan or NPCID.Angler) && !IsDungeonEncounterNpc;

        internal void KillTownNpc(bool killedByPlayer = false)
        {
            _townLife = 0;
            SoundManager.PlayNpcKilled();
            if (killedByPlayer && NpcId == NPCID.Clothier) ClothierKilled?.Invoke(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private bool ApplyTownDamage(int damage, bool killedByPlayer)
        {
            _townLife -= damage;
            PopupTextManager.SpawnCombatDamage(damage, false, Center);
            if (_townLife > 0)
            {
                SoundManager.PlayNpcHit();
                return true;
            }

            KillTownNpc(killedByPlayer);
            return false;
        }

        private bool UpdateTownLiquid()
        {
            int contacts = TerrariaPhysics.GetLiquidContacts(_world, Center, new Vector2(HalfWidth * 2f, Height));
            _townLiquidContacts = contacts;
            bool lava = (contacts & (1 << LiquidSim.LiquidLava)) != 0;
            if (lava && !IsDungeonEncounterNpc && NpcId != NPCID.TaxCollector && Time.time >= _townLavaHitAfter)
            {
                _townLavaHitAfter = Time.time + 30f * TerrariaPhysics.FixedTickDt;
                if (Time.time >= _townFireUntil) _townFireTickAfter = Time.time + 1f;
                _townFireUntil = Time.time + 420f * TerrariaPhysics.FixedTickDt;
                int defense = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(NpcId)?.defense ?? 15 : 15;
                if (!ApplyTownDamage(Mathf.Max(1, 50 - Mathf.CeilToInt(defense * 0.5f)), false)) return false;
            }
            else if (!lava && contacts != 0)
            {
                _townFireUntil = 0f;
            }

            if (Time.time < _townFireUntil && Time.time >= _townFireTickAfter)
            {
                _townFireTickAfter = Time.time + 1f;
                if (!ApplyTownDamage(4, false)) return false;
            }

            // Vanilla NPC drowning: submerged head in water/honey drains 200 breath (7 ticks/step), then deals 2 dmg/step.
            Vector2 headCenter = new Vector2(transform.position.x, transform.position.y + Height * 0.78f);
            int headContacts = TerrariaPhysics.GetLiquidContacts(_world, headCenter, new Vector2(HalfWidth * 1.4f, 0.55f));
            bool headSubmerged = (headContacts & ((1 << LiquidSim.LiquidWater) | (1 << LiquidSim.LiquidHoney))) != 0;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            if (headSubmerged && !IsDungeonEncounterNpc && NpcId != NPCID.SkeletonMerchant)
            {
                _townBreathAccum += dt;
                float stepInterval = 7f * TerrariaPhysics.FixedTickDt;
                while (_townBreathAccum >= stepInterval)
                {
                    _townBreathAccum -= stepInterval;
                    if (_townBreath > 0)
                    {
                        _townBreath--;
                        if (++_townBubbleStep >= 3)
                        {
                            _townBubbleStep = 0;
                            DustManager.SpawnBubble(headCenter + new Vector2(Random.Range(-0.2f, 0.2f), 0.1f));
                        }
                    }
                    else
                    {
                        if (!ApplyTownDamage(2, false)) return false;
                    }
                }
            }
            else
            {
                _townBreathAccum = 0f;
                _townBubbleStep = 0;
                if (_townBreath < 200)
                    _townBreath = Mathf.Min(200, _townBreath + Mathf.Max(1, Mathf.RoundToInt(180f * dt)));
            }

            if (!IsShimmered && (contacts & (1 << LiquidSim.LiquidShimmer)) != 0 && CanShimmerTownNpc(NpcId))
            {
                _world.ShimmeredTownNpcIds.Add(NpcId);
                ApplyTownShimmerAppearance();
                DustManager.SpawnColorBurst(Center, TownShimmerTint, 14);
                SoundManager.Play("Item_176", 0.65f, 0.06f);
            }
            return true;
        }

        private void ApplyTownShimmerAppearance()
        {
            if (IsShimmered || _visualRoot == null) return;
            IsShimmered = true;
            foreach (var renderer in _visualRoot.GetComponentsInChildren<SpriteRenderer>(true))
                renderer.color *= TownShimmerTint;
        }

        private static bool CanShimmerTownNpc(int npcId) => npcId is
            NPCID.Guide or NPCID.Merchant or NPCID.Nurse or NPCID.Painter or NPCID.DyeTrader or
                NPCID.BestiaryGirl or NPCID.Golfer or NPCID.PartyGirl or NPCID.Angler or NPCID.Stylist or
                NPCID.Demolitionist or NPCID.Dryad or NPCID.DD2Bartender or NPCID.ArmsDealer or NPCID.GoblinTinkerer
                or NPCID.WitchDoctor or NPCID.Clothier or NPCID.Mechanic or NPCID.TaxCollector or NPCID.Pirate or
                NPCID.Truffle or NPCID.Wizard or NPCID.Steampunker or NPCID.Cyborg or NPCID.SantaClaus or
                NPCID.Princess or NPCID.OldMan or NPCID.SkeletonMerchant or NPCID.TravellingMerchant;

        private void UpdatePhysics(float dt)
        {
            float npcGrav = TerrariaPhysics.NpcDefaultGravity;
            float npcMaxFall = TerrariaPhysics.NpcMaxFallSpeed;
            if (_world != null)
            {
                float liqGravMult = TerrariaPhysics.SampleLiquidGravityMultiplier(
                    _world,
                    WorldMap.WorldToTileX(transform.position.x),
                    WorldMap.WorldToTileY(transform.position.y + 0.5f),
                    out float liqCapScale);
                npcGrav *= liqGravMult;
                npcMaxFall *= liqCapScale;
            }
            _velocity.y = Mathf.Max(-npcMaxFall, _velocity.y - npcGrav * dt);
            Vector2 pos = transform.position;

            float horizLiquidScale = (_townLiquidContacts & (1 << LiquidSim.LiquidHoney)) != 0
                ? 0.25f
                : (_townLiquidContacts != 0 ? 0.5f : 1f);
            float targetX = pos.x + _velocity.x * horizLiquidScale * dt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y)))
            {
                pos.x = targetX;
            }
            else if (_isGrounded && !OverlapsSolid(new Vector2(targetX, pos.y + 1.05f)))
            {
                pos.x = targetX;
                pos.y = Mathf.Ceil(pos.y + 0.01f);
            }
            else
            {
                _velocity.x = 0f;
                if (_moveDir != 0)
                    _moveDir = -_moveDir;
            }

            float targetY = pos.y + _velocity.y * dt;
            if (_velocity.y <= 0f)
            {
                if (CheckGroundSupport(pos.x, pos.y, targetY, out float snapY))
                {
                    pos.y = snapY;
                    _velocity.y = 0f;
                    _isGrounded = true;
                }
                else
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }
            else
            {
                if (!OverlapsSolid(new Vector2(pos.x, targetY)))
                    pos.y = targetY;
                else
                    _velocity.y = 0f;
                _isGrounded = false;
            }

            pos.x = Mathf.Clamp(pos.x, 2f, _world.Width - 2f);
            pos.y = Mathf.Clamp(pos.y, -(_world.Height - 3f), -2f);
            transform.position = new Vector3(pos.x, pos.y, -0.08f);
        }

    }
}
