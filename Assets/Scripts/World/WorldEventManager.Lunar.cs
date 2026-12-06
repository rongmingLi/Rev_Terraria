using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.World
{
    public partial class WorldEventManager
    {
        private sealed class LunarSector
        {
            public int PillarId { get; }
            public int FragmentId { get; }
            public string Name { get; }
            public int[] Enemies { get; }
            public EnemyEntity Pillar;
            public Vector2 Center;
            public int ShieldKills;

            public LunarSector(int pillarId, int fragmentId, string name, params int[] enemies)
            {
                PillarId = pillarId;
                FragmentId = fragmentId;
                Name = name;
                Enemies = enemies;
            }
        }

        private readonly LunarSector[] _lunarSectors =
        {
            new LunarSector(NPCID.LunarTowerSolar, ItemID.FragmentSolar, "日耀柱",
                NPCID.SolarDrakomire, NPCID.SolarSroller, NPCID.SolarCorite, NPCID.SolarSpearman),
            new LunarSector(NPCID.LunarTowerVortex, ItemID.FragmentVortex, "星旋柱",
                NPCID.VortexRifleman, NPCID.VortexHornet, NPCID.VortexSoldier),
            new LunarSector(NPCID.LunarTowerNebula, ItemID.FragmentNebula, "星云柱",
                NPCID.NebulaBrain, NPCID.NebulaHeadcrab, NPCID.NebulaBeast, NPCID.NebulaSoldier),
            new LunarSector(NPCID.LunarTowerStardust, ItemID.FragmentStardust, "星尘柱",
                NPCID.StardustCellBig, NPCID.StardustJellyfishBig, NPCID.StardustSpiderBig, NPCID.StardustSoldier)
        };
        private static readonly float[] LunarPositions = { 0.16f, 0.34f, 0.66f, 0.84f };
        private int _activeLunarPillars;
        private float _lunarSectorHalfWidth;
        internal bool IsLunarEventActive => _activeLunarPillars > 0;

        internal void ResetLunarEvent()
        {
            foreach (var sector in _lunarSectors)
            {
                if (sector.Pillar != null && sector.Pillar.IsAlive)
                    Destroy(sector.Pillar.gameObject);
                sector.Pillar = null;
            }
            _activeLunarPillars = 0;
        }

        internal void BeginLunarEvent(WorldMap world, EnemyManager enemyMgr)
        {
            if (world == null || enemyMgr == null || IsLunarEventActive) return;

            _lunarSectorHalfWidth = Mathf.Min(160f, world.Width * 0.084f);
            for (int i = 0; i < _lunarSectors.Length; i++)
            {
                var sector = _lunarSectors[i];
                int x = Mathf.Clamp(Mathf.RoundToInt(world.Width * LunarPositions[i]), 5, world.Width - 6);
                int y = Mathf.Max(5, (int)world.SurfaceLayer - 65);
                while (y < world.Height - 10 && !TileRules.IsSolid(world, x, y))
                    y++;

                Vector2 feet = new Vector2(WorldMap.TileToWorldX(x), -y + 6f);
                var pillar = enemyMgr.SpawnNpcById(sector.PillarId, feet);
                if (pillar == null) continue;
                pillar.IsLunarEventPillar = true;
                pillar.LunarSectorIndex = i;
                pillar.DontTakeDamage = true;
                sector.Pillar = pillar;
                sector.Center = pillar.Center;
                sector.ShieldKills = 100;
                _activeLunarPillars++;
            }
            if (IsLunarEventActive)
                EmitStatus("天界生物正在入侵！", VanillaChatColors.BossOrInvasion);
        }

        internal int GetLunarSectorAt(Vector2 position)
        {
            if (!IsLunarEventActive) return -1;
            for (int i = 0; i < _lunarSectors.Length; i++)
            {
                var sector = _lunarSectors[i];
                Vector2 delta = position - sector.Center;
                if (sector.Pillar != null && sector.Pillar.IsAlive &&
                    Mathf.Abs(delta.x) < _lunarSectorHalfWidth && Mathf.Abs(delta.y) < 100f)
                    return i;
            }
            return -1;
        }

        internal int PickLunarEnemy(int sectorIndex)
        {
            int[] enemies = _lunarSectors[sectorIndex].Enemies;
            return enemies[Random.Range(0, enemies.Length)];
        }

        internal void OnLunarEnemyDefeated(EnemyEntity enemy, TerrariaWorldController worldCtrl)
        {
            int i = enemy.LunarSectorIndex;
            if (!IsLunarEventActive || i < 0 || i >= _lunarSectors.Length) return;

            var sector = _lunarSectors[i];
            if (sector.Pillar == enemy)
            {
                sector.Pillar = null;
                _activeLunarPillars--;
                worldCtrl?.SpawnDrop(sector.FragmentId, Random.Range(12, 61), enemy.Center);
                string message = IsLunarEventActive ? $"{sector.Name}已被摧毁。" : "四座天界柱已被摧毁。";
                EmitStatus(message, VanillaChatColors.WorldEvent);
            }
            else if (sector.Pillar != null && sector.ShieldKills > 0 && --sector.ShieldKills == 0)
            {
                sector.Pillar.DontTakeDamage = false;
                EmitStatus($"{sector.Name}的护盾已经消失。", VanillaChatColors.BossOrInvasion);
            }
        }
    }
}
