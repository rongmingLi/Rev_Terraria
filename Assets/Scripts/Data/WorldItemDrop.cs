using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    /// <summary>
    /// Dropped item entity in world space with tile landing, bobbing, Shimmer transmutation, and magnetic pickup.
    /// </summary>
    public class WorldItemDrop : MonoBehaviour
    {
        public static readonly List<WorldItemDrop> ActiveDrops = new List<WorldItemDrop>();

        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private int _itemId;
        private int _stack;
        private Vector2 _velocity;
        private float _age;
        private float _pickupDelay = 0.25f;
        private bool _hasPullTarget;
        private Vector2 _pullTarget;
        private bool _shimmered;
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

        public void Setup(WorldMap world, int itemId, int stack, Sprite sprite, TerrariaWorldController worldCtrl = null, byte prefix = 0)
        {
            Prefix = prefix;
            _world = world;
            _worldCtrl = worldCtrl;
            _itemId = itemId;
            _stack = stack;
            _velocity = new Vector2(Random.Range(-2.5f, 2.5f), Random.Range(3.5f, 5.5f));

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

            if (_hasPullTarget)
            {
                _hasPullTarget = false;
                Vector2 p = transform.position;
                Vector2 toTarget = _pullTarget - p;
                float dist = toTarget.magnitude;
                if (dist > 0.001f)
                {
                    float speed = Mathf.Lerp(16f, 24f, Mathf.Clamp01(1f - dist / 6f));
                    Vector2 step = toTarget / dist * Mathf.Min(dist, speed * dt);
                    _velocity = step / Mathf.Max(dt, 0.0001f);
                    transform.position = new Vector3(p.x + step.x, p.y + step.y, -0.2f);
                }
                return;
            }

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
            _velocity.y = Mathf.Max(-itemMaxFall, _velocity.y - itemGrav * dt);

            Vector3 pos = transform.position;
            float nextX = pos.x + _velocity.x * dt;
            if (!Collides(nextX, pos.y))
                pos.x = nextX;
            else
                _velocity.x = -_velocity.x * 0.4f;

            float nextY = pos.y + _velocity.y * dt;
            if (!Collides(pos.x, nextY))
            {
                pos.y = nextY;
            }
            else
            {
                if (_velocity.y < 0f)
                {
                    int ty = WorldMap.WorldToTileY(nextY - 0.35f);
                    pos.y = -ty + 0.35f;
                    _velocity.x *= 0.7f;
                }
                _velocity.y = 0f;
            }

            transform.position = pos;

            if (!_shimmered && _age > 0.55f && _world != null && _worldCtrl != null)
            {
                int stx = WorldMap.WorldToTileX(pos.x);
                int sty = WorldMap.WorldToTileY(pos.y);
                if (_world.InBounds(stx, sty))
                {
                    int idx = _world.Index(stx, sty);
                    if (_world.LiquidType[idx] == 3 && _world.Liquid[idx] >= 64)
                    {
                        if (ShimmerSystem.TryTransformOrDecraft(_itemId, _stack, out int outId, out int outStack, out int consumed, ShimmerScratch))
                        {
                            _shimmered = true;
                            DustManager.SpawnColorBurst(pos, new Color(0.84f, 0.58f, 1.0f), 14);
                            SoundManager.Play("Item_176", 0.65f, 0.06f);
                            Vector2 spawnPt = (Vector2)pos + new Vector2(0f, 0.45f);
                            if (outId > 0)
                                _worldCtrl.SpawnDrop(outId, outStack, spawnPt);
                            else
                            {
                                for (int k = 0; k < ShimmerScratch.Count; k++)
                                    _worldCtrl.SpawnDrop(ShimmerScratch[k].itemId, ShimmerScratch[k].stack, spawnPt);
                            }
                            int rem = _stack - consumed;
                            if (rem <= 0) Destroy(gameObject);
                            else { _stack = rem; _shimmered = false; }
                        }
                    }
                }
            }
        }

        public bool CanBePickedUp => _pickupDelay <= 0f;

        public void PullToward(Vector2 targetPos, float dt)
        {
            _pullTarget = targetPos;
            _hasPullTarget = true;
        }

        private bool Collides(float wx, float wy)
        {
            if (_world == null) return false;
            int tx = WorldMap.WorldToTileX(wx);
            int ty = WorldMap.WorldToTileY(wy - 0.3f);
            return TileRules.IsSolid(_world, tx, ty);
        }
    }
}
