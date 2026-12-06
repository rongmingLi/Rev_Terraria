using System.Collections.Generic;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyEntity
    {
        private bool IsDungeonHazard => _npcId is NPCID.SpikeBall or NPCID.BlazingWheel;
        private readonly List<SpriteRenderer> _spikeBallChain = new List<SpriteRenderer>();
        private Vector2 _spikeBallAnchor;
        private float _spikeBallReach;
        private float _spikeBallSwingSide;
        private const float WheelSurfaceProbe = 0.26f;
        private Vector2 _wheelDirection;
        private Vector2 _wheelSupport = Vector2.down;
        private float _wheelCornerTravel;

        private void UpdateDungeonSpikeBall(float dt)
        {
            if (_spikeBallReach == 0f) FindSpikeBallAnchor();

            _animTimer += dt;
            float reach = _spikeBallReach + Mathf.Sin(_animTimer * 4.3f) * 0.2f;
            float swingLimit = Mathf.Acos(Mathf.Clamp((_height * 0.5f + 0.1f) / reach, 0.36f, 0.98f));
            float angle = Mathf.Sin(_animTimer * 2.15f) * swingLimit;
            Vector2 ray = new Vector2(Mathf.Sin(angle), _spikeBallSwingSide * Mathf.Cos(angle));
            for (float distance = reach; distance >= 1.15f; distance -= 0.2f)
            {
                Vector2 feet = _spikeBallAnchor + ray * distance - Vector2.up * (_height * 0.5f);
                if (OverlapsSolid(feet) || !HasLineOfSight(_spikeBallAnchor, feet + Vector2.up * (_height * 0.5f))) continue;
                transform.position = new Vector3(feet.x, feet.y, -0.08f);
                break;
            }

            if (_sr != null) _sr.transform.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
            DrawSpikeBallChain();
        }

        private void FindSpikeBallAnchor()
        {
            int x = WorldMap.WorldToTileX(transform.position.x);
            int floor = WorldMap.WorldToTileY(transform.position.y);
            _spikeBallAnchor = new Vector2(WorldMap.TileToWorldX(x), -floor);
            _spikeBallSwingSide = 1f;
            _spikeBallReach = 2.6f;

            for (int y = floor - 1; y >= floor - 14 && _world.InBounds(x, y); y--)
            {
                if (!TileRules.IsSolid(_world, x, y)) continue;
                int height = floor - y - 1;
                if (height >= 3 && DungeonHabitat.IsDungeonBrick(_world.GetTileType(x, y)))
                {
                    _spikeBallAnchor.y = -y - 1;
                    _spikeBallSwingSide = -1f;
                }
                _spikeBallReach = Mathf.Clamp(height - 1.35f, 1.55f, 4.8f);
                break;
            }
        }

        private void DrawSpikeBallChain()
        {
            Sprite sprite = _manager?.GetDungeonChainSprite();
            if (sprite == null || _sr == null) return;

            Vector2 span = Center - _spikeBallAnchor;
            float length = span.magnitude;
            Vector2 direction = span.normalized;
            Quaternion rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
            int used = 0;
            for (float d = 0.17f; d < length - 0.4f; d += 0.5f)
            {
                if (used == _spikeBallChain.Count)
                {
                    var linkObject = new GameObject("Spike ball chain link");
                    linkObject.transform.SetParent(transform, false);
                    var link = linkObject.AddComponent<SpriteRenderer>();
                    link.sprite = sprite;
                    link.sortingOrder = _sr.sortingOrder - 1;
                    _spikeBallChain.Add(link);
                }

                SpriteRenderer segment = _spikeBallChain[used++];
                Vector2 position = _spikeBallAnchor + direction * d;
                segment.transform.SetPositionAndRotation(new Vector3(position.x, position.y, -0.07f), rotation);
                segment.enabled = true;
            }
            for (int i = used; i < _spikeBallChain.Count; i++)
                _spikeBallChain[i].enabled = false;
        }

        private void UpdateDungeonBlazingWheel(float dt)
        {
            if (_wheelDirection == Vector2.zero)
                _wheelDirection = _player.Center.x < Center.x ? Vector2.left : Vector2.right;

            float travel = 22.5f * dt;
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / 0.12f));
            for (int step = 0; step < steps; step++)
                MoveBlazingWheelAlongSurface(travel / steps, dt / steps);

            _animTimer += dt * 13f;
            if (_sr != null && _frames != null && _frames.Length > 0)
            {
                _sr.sprite = _frames[(int)_animTimer % _frames.Length];
                float roll = Vector2.Dot(_wheelDirection, new Vector2(-_wheelSupport.y, _wheelSupport.x));
                _sr.transform.Rotate(0f, 0f, -roll * travel / (_height * 0.5f) * Mathf.Rad2Deg);
            }
        }

        private void MoveBlazingWheelAlongSurface(float distance, float dt)
        {
            Vector2 feet = transform.position;
            Vector2 forward = feet + _wheelDirection * distance;
            bool hasSupport = OverlapsSolid(feet + _wheelSupport * WheelSurfaceProbe);
            if (hasSupport) _wheelCornerTravel = 0f;
            if (OverlapsSolid(forward))
            {
                _wheelCornerTravel = 0f;
                Vector2 turn = -_wheelSupport;
                if (OverlapsSolid(feet + turn * distance))
                    _wheelDirection = -_wheelDirection;
                else
                {
                    _wheelSupport = _wheelDirection;
                    _wheelDirection = turn;
                }
                return;
            }

            if (hasSupport || _wheelCornerTravel > 0f)
            {
                _vel = Vector2.zero;
                transform.position = new Vector3(forward.x, forward.y, -0.08f);
                if (!hasSupport)
                {
                    _wheelCornerTravel -= distance;
                    return;
                }
                if (OverlapsSolid(forward + _wheelSupport * WheelSurfaceProbe)) return;

                var outerSupport = -_wheelDirection;
                if (!OverlapsSolid(forward + _wheelSupport * WheelSurfaceProbe + outerSupport * WheelSurfaceProbe))
                {
                    ReleaseBlazingWheelSurface();
                    return;
                }

                // Advance around the edge until the wheel can touch the next face.
                _wheelDirection = _wheelSupport;
                _wheelSupport = outerSupport;
                _wheelCornerTravel = WheelSurfaceProbe;
                return;
            }

            ReleaseBlazingWheelSurface();
            _vel.y = Mathf.Max(-22.5f, _vel.y - 45f * dt);
            MoveWithTiles(dt, autoStep: false);
        }

        private void ReleaseBlazingWheelSurface()
        {
            _wheelCornerTravel = 0f;
            if (_wheelDirection.x == 0f) _wheelDirection = -_wheelSupport;
            _wheelSupport = Vector2.down;
        }
    }
}
