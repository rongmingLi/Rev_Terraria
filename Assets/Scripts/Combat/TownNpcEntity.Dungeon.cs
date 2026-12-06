using System;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.UI;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class TownNpcEntity
    {
        internal event Action<TownNpcEntity> ClothierKilled;

        private float _clothierImmuneUntil;

        internal bool TryHurtClothier(int rawDamage)
        {
            if (NpcId != NPCID.Clothier || _townLife <= 0 || rawDamage <= 0 ||
                Time.time < _clothierImmuneUntil)
                return false;

            int damage = Mathf.Max(1, rawDamage - 7);
            _clothierImmuneUntil = Time.time + 0.33f;
            ApplyTownDamage(damage, killedByPlayer: true);
            return true;
        }
    }
}
