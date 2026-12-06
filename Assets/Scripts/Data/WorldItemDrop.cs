using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    /// <summary>
    /// Dropped item entity in world space with tile collision, Shimmer transmutation, and magnetic pickup.
    /// </summary>
    public class WorldItemDrop : MonoBehaviour
    {
        public static readonly List<WorldItemDrop> ActiveDrops = new List<WorldItemDrop>();
        internal const float HalfSize = 8f / TerrariaPhysics.PixelsPerTile;

        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private int _itemId;
        private int _stack;
        private Vector2 _velocity;
        private float _age;
        private float _nextStackCheck;
        private float _pickupDelay = 0.25f;
        private bool _hasPullTarget;
        private Vector2 _pullTarget;
        private float _pullPlayerVelocityX;
        private bool _shimmered;
        private bool _risingFromShimmer;
        private bool _transformedInCurrentContact;
        private int _worldStackLimit;
        private static readonly Vector2 CollisionSize = Vector2.one * (2f * HalfSize);
        private static readonly List<(int itemId, int stack)> ShimmerScratch = new List<(int, int)>(8);

        public int ItemId => _itemId;
        public int Stack => _stack;
        public byte Prefix { get; private set; }
        public void SetStack(int stack) => _stack = Mathf.Max(0, stack);

        public void SetThrowKinematics(Vector2 velocity, float pickupDelay = 1.0f)
        {
            _velocity = velocity;
            _pickupDelay = Mathf.Max(0.25f, pickupDelay);
        }

        internal static void MakeRoomForDrop(WorldMap world)
        {
            // Item.PickAnItemSlotToSpawnItemOn scans 400 world-item slots before reusing one.
            const int maxWorldDrops = 400;
            if (ActiveDrops.Count < maxWorldDrops) return;

            int activeCount = 0;
            WorldItemDrop oldest = null;
            foreach (WorldItemDrop drop in ActiveDrops)
            {
                if (drop == null || drop._world != world || drop._stack <= 0) continue;
                activeCount++;
                if (oldest == null || drop._age > oldest._age) oldest = drop;
            }
            if (activeCount < maxWorldDrops || oldest == null) return;

            oldest._stack = 0;
            oldest.gameObject.SetActive(false);
            Destroy(oldest.gameObject);
        }

        public void Setup(WorldMap world, int itemId, int stack, Sprite sprite, TerrariaWorldController worldCtrl = null, byte prefix = 0)
        {
            Prefix = prefix;
            _world = world;
            _worldCtrl = worldCtrl;
            _itemId = itemId;
            _stack = stack;
            if (worldCtrl?.ItemDefinitions?.TryGet(itemId, out var definition) == true &&
                (definition.createTile >= 0 || definition.createWall > 0))
                _worldStackLimit = definition.maxStack;
            // Item.NewItem gives normal world drops velocities in tenths of a pixel per tick.
            _velocity = new Vector2(Random.Range(-30, 31), -Random.Range(-40, -15)) *
                (0.1f * TerrariaPhysics.VelocityScale);

            var sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 5;
            // Scale large sprites gently to ~0.9 tile size for clean ground readability
            if (sprite != null)
            {
                float maxDim = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
                if (maxDim > 1.15f)
                    transform.localScale = Vector3.one * (1.05f / maxDim);
            }
        }

        private void OnEnable() => ActiveDrops.Add(this);
        private void OnDisable() => ActiveDrops.Remove(this);

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _age += dt;
            if (_pickupDelay > 0f) _pickupDelay -= dt;
            if (_stack <= 0 || CheckLavaDeath(transform.position)) return;

            bool touchingShimmer = InShimmer(transform.position);
            if (_risingFromShimmer && !touchingShimmer) _risingFromShimmer = false;
            if (!_hasPullTarget && CanBePickedUp && !touchingShimmer && _stack < _worldStackLimit && _age >= _nextStackCheck)
            {
                _nextStackCheck = _age + 6f / TerrariaPhysics.TicksPerSecond;
                StackNearbyDrops();
            }

            if (_hasPullTarget)
            {
                _hasPullTarget = false;
                Vector2 separation = _pullTarget - (Vector2)transform.position;
                _velocity.x = StepPullAxis(_velocity.x, separation.x, _pullPlayerVelocityX, dt);
                _velocity.y = StepPullAxis(_velocity.y, separation.y, 0f, dt);
            }
            else
            {
                ApplyDropGravity(dt);
            }

            Vector2 pos = MoveDrop((Vector2)transform.position, dt);
            transform.position = new Vector3(pos.x, pos.y, transform.position.z);
            if (CheckLavaDeath(pos)) return;
            touchingShimmer = InShimmer(pos);
            if (!touchingShimmer) _transformedInCurrentContact = false;
            if (!_shimmered && !_transformedInCurrentContact && _age > 0.55f && touchingShimmer && _worldCtrl != null)
            {
                if (ShimmerSystem.TryTransformOrDecraft(_itemId, _stack, out int outId, out int outStack, out int consumed, ShimmerScratch))
                {
                    _transformedInCurrentContact = true;
                    DustManager.SpawnColorBurst(pos, new Color(0.84f, 0.58f, 1f), 14);
                    SoundManager.Play("Item_176", 0.65f, 0.06f);
                    if (outId > 0)
                        _worldCtrl.SpawnShimmeredDrop(outId, outStack, pos);
                    else
                        for (int i = 0; i < ShimmerScratch.Count; i++)
                            _worldCtrl.SpawnShimmeredDrop(ShimmerScratch[i].itemId, ShimmerScratch[i].stack, pos);
                    _stack -= consumed;
                    if (_stack <= 0) Destroy(gameObject);
                }
            }
        }

        private void ApplyDropGravity(float dt)
        {
            float itemGrav = TerrariaPhysics.ItemDefaultGravity;
            float itemMaxFall = TerrariaPhysics.ItemMaxFallSpeed;
            if (_world != null)
            {
                int ltx = WorldMap.WorldToTileX(transform.position.x);
                int lty = WorldMap.WorldToTileY(transform.position.y);
                float liqGravMult = TerrariaPhysics.SampleLiquidGravityMultiplier(_world, ltx, lty, out float liqCapScale);
                itemGrav *= liqGravMult;
                itemMaxFall *= liqCapScale;
                if (liqGravMult < 1f)
                    _velocity.x *= Mathf.Pow(0.6f, dt * 60f * 0.15f);
            }
            _velocity.y = _risingFromShimmer ? TerrariaPhysics.VelocityScale :
                Mathf.Max(-itemMaxFall, _velocity.y - itemGrav * dt);
        }

        private Vector2 MoveDrop(Vector2 pos, float dt)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(_velocity.magnitude * dt / 0.3f));
            float stepTime = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector2 target = pos + Vector2.right * (_velocity.x * stepTime);
                if (_velocity.x != 0f)
                {
                    pos = MoveToContact(pos, target);
                    if (pos.x != target.x) _velocity.x = 0f;
                }

                if (_velocity.y != 0f)
                {
                    target = pos + Vector2.up * (_velocity.y * stepTime);
                    Vector2 contact = target;
                    if (_velocity.y < 0f)
                        contact.y = LimitDropToPlatform(pos, target.y);
                    pos = MoveToContact(pos, contact);
                    if (pos.y != target.y)
                    {
                        if (_velocity.y < 0f) _velocity.x *= 0.7f;
                        _velocity.y = 0f;
                        _risingFromShimmer = false;
                    }
                }
            }
            return pos;
        }

        private float LimitDropToPlatform(Vector2 current, float targetY)
        {
            if (_world == null) return targetY;
            float bottom = current.y - HalfSize;
            int start = Mathf.CeilToInt(-bottom);
            int end = Mathf.FloorToInt(HalfSize - targetY);
            int left = WorldMap.WorldToTileX(current.x - HalfSize + 0.005f);
            int right = WorldMap.WorldToTileX(current.x + HalfSize - 0.005f);
            for (int y = start; y <= end; y++)
            for (int x = left; x <= right; x++)
                if (TileRules.IsSolidTop(_world, x, y))
                    return -y + HalfSize;
            return targetY;
        }

        private Vector2 MoveToContact(Vector2 current, Vector2 blocked)
        {
            if (!Collides(blocked.x, blocked.y)) return blocked;
            // Keep the last free position so a drop rests at the collision face.
            for (int i = 0; i < 5; i++)
            {
                Vector2 mid = (current + blocked) * 0.5f;
                if (Collides(mid.x, mid.y)) blocked = mid;
                else current = mid;
            }
            return current;
        }

        private void StackNearbyDrops()
        {
            // TryCombiningIntoNearbyItems uses a 30-pixel Manhattan distance at 16 pixels per tile.
            const float stackReach = 30f / 16f;
            for (int i = ActiveDrops.IndexOf(this) + 1; i < ActiveDrops.Count && _stack < _worldStackLimit; i++)
            {
                WorldItemDrop other = ActiveDrops[i];
                if (other == null || other == this || other._world != _world || other._itemId != _itemId ||
                    other.Prefix != Prefix || other._shimmered != _shimmered || other._hasPullTarget || !other.CanBePickedUp)
                    continue;

                Vector3 position = transform.position;
                Vector3 offset = other.transform.position - position;
                if (Mathf.Abs(offset.x) + Mathf.Abs(offset.y) > stackReach || other.InShimmer(other.transform.position))
                    continue;

                int transferred = Mathf.Min(_worldStackLimit - _stack, other._stack);
                _stack += transferred;
                other._stack -= transferred;
                float fraction = (float)transferred / _stack;
                Vector3 mergedPosition = position + offset * fraction;
                if (!Collides(mergedPosition.x, mergedPosition.y))
                    transform.position = mergedPosition;
                _velocity = Vector2.Lerp(_velocity, other._velocity, fraction);
                if (other._stack == 0) Destroy(other.gameObject);
            }
        }

        public bool CanBePickedUp => _stack > 0 && _pickupDelay <= 0f && !_risingFromShimmer;
        internal bool IsInWorld(WorldMap world) => _world == world;

        internal void BeginShimmerRise()
        {
            _shimmered = true;
            _risingFromShimmer = true;
            _velocity = Vector2.up * TerrariaPhysics.VelocityScale;
        }

        private bool CheckLavaDeath(Vector2 center)
        {
            if ((TerrariaPhysics.GetLiquidContacts(_world, center, CollisionSize) & (1 << LiquidSim.LiquidLava)) == 0)
                return false;
            if (_itemId == ItemID.GuideVoodooDoll)
            {
                _worldCtrl?.Enemies?.SacrificeGuide(center, _stack);
            }
            else
            {
                if (_worldCtrl?.ItemDefinitions?.TryGet(_itemId, out var item) != true || item.rare is not (0 or -1))
                    return false;
                if (_itemId is ItemID.Fireblossom or ItemID.FireblossomSeeds or ItemID.Obsidian or ItemID.Hellstone or
                    ItemID.HellstoneBar or ItemID.Grate or ItemID.LivingFireBlock or ItemID.EmptyBucket or
                    ItemID.WaterBucket or ItemID.LavaBucket or ItemID.HoneyBucket or ItemID.MinecartTrack or
                    ItemID.BoosterTrack or ItemID.PressureTrack or ItemID.CrispyHoneyBlock or ItemID.Chain or
                    ItemID.InletPump or ItemID.OutletPump)
                    return false;
            }

            _stack = 0;
            DustManager.SpawnColorBurst(center, new Color(1f, 0.43f, 0.14f), 7, 2.5f);
            SoundManager.PlaySplash();
            Destroy(gameObject);
            return true;
        }

        internal void PullToward(Vector2 targetPos, float playerVelocityX)
        {
            _pullTarget = targetPos;
            _pullPlayerVelocityX = playerVelocityX;
            _hasPullTarget = true;
        }

        private static float StepPullAxis(float velocity, float separation, float playerVelocity, float dt)
        {
            const float pullAcceleration = 0.45f * TerrariaPhysics.AccelScale;
            const float maxPullSpeed = 4f * TerrariaPhysics.VelocityScale;
            if (Mathf.Abs(separation) < 0.01f)
                return Mathf.MoveTowards(velocity, playerVelocity, pullAcceleration * dt);
            float direction = Mathf.Sign(separation);
            float acceleration = pullAcceleration * (velocity * direction < 0f ? 1.75f : 1f);
            return Mathf.MoveTowards(velocity, playerVelocity + direction * maxPullSpeed, acceleration * dt);
        }

        private bool InShimmer(Vector2 position) =>
            (TerrariaPhysics.GetLiquidContacts(_world, position, CollisionSize) & (1 << LiquidSim.LiquidShimmer)) != 0;

        private bool Collides(float wx, float wy)
        {
            if (_world == null) return false;
            const float skin = 0.005f;
            float left = wx - HalfSize + skin, right = wx + HalfSize - skin;
            float top = wy + HalfSize - skin, bottom = wy - HalfSize + skin;
            int minX = WorldMap.WorldToTileX(left), maxX = WorldMap.WorldToTileX(right);
            int minY = WorldMap.WorldToTileY(top), maxY = WorldMap.WorldToTileY(bottom);
            for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                if (!TileRules.IsSolid(_world, x, y)) continue;
                TerrariaPhysics.GetTileVerticalBounds(_world, x, y, left, right, out float floor, out float ceiling);
                if (bottom < floor && top > ceiling) return true;
            }
            return false;
        }
    }
}
