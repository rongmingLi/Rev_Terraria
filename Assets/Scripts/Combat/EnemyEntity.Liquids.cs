using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyEntity
    {
        private int _npcLiquidContacts;
        private int _prevNpcLiquidContacts;
        private float _nextNpcRippleTime;
        private float _lavaHitAfter;
        private bool _transformedInShimmer;

        private bool UpdateNpcLiquid()
        {
            if (IsDungeonHazard || IsLunarEventPillar) return true;
            _npcLiquidContacts = TerrariaPhysics.GetLiquidContacts(_world, Center,
                new Vector2(_halfW * 2f, _height));

            bool enteredOrExited = (_prevNpcLiquidContacts == 0) != (_npcLiquidContacts == 0);
            _prevNpcLiquidContacts = _npcLiquidContacts;
            if (enteredOrExited)
            {
                float velPx = _vel.magnitude / TerrariaPhysics.VelocityScale;
                float s = Mathf.Clamp(0.15f * Mathf.Sqrt(Mathf.Max(0.4f, velPx)) * 2.0f, 0.10f, 0.38f);
                WaterWaveField.QueueRipple(Center, radius: 1.10f, strength: s);
                TerrariaChunkRenderer.EmitWaterRippleImpulse(Center.x, Center.y, amplitude: 0.07f, maxRadius: 2.6f, duration: 0.55f);
            }
            else if (_npcLiquidContacts != 0 && _vel.sqrMagnitude > 1.2f && Time.time >= _nextNpcRippleTime)
            {
                _nextNpcRippleTime = Time.time + 0.18f;
                float velPx = _vel.magnitude / TerrariaPhysics.VelocityScale;
                float s = Mathf.Clamp(0.025f * Mathf.Sqrt(velPx) * 2.4f, 0.04f, 0.16f);
                WaterWaveField.QueueDirectionalWake(Center, _vel, radius: 0.90f, strength: s);
            }

            bool lava = (_npcLiquidContacts & (1 << LiquidSim.LiquidLava)) != 0;
            if (!lava && _npcLiquidContacts != 0) _onFireTimer = 0f;
            EnemyEntity host = RealLifeHost != null ? RealLifeHost : this;
            if (lava && !IsLavaImmuneNpc(_npcId) && Time.time >= host._lavaHitAfter &&
                ApplyHitDamage(50, 0f, 0f, false, 0, environmental: true))
            {
                host._lavaHitAfter = Time.time + 30f * TerrariaPhysics.FixedTickDt;
                ApplyDebuff(BuffID.OnFire, 420f * TerrariaPhysics.FixedTickDt);
                if (!IsAlive) return false;
            }

            bool inShimmer = (_npcLiquidContacts & (1 << LiquidSim.LiquidShimmer)) != 0;
            if (!inShimmer) _transformedInShimmer = false;
            if (!inShimmer || _transformedInShimmer || _manager == null) return true;

            int baseId = _npcId;
            if (baseId < 0 && GameDataRegistry.IsInitialized)
                baseId = GameDataRegistry.NPCs.GetById(baseId)?.baseNpcId ?? baseId;
            int target = GetShimmerNpcType(baseId);
            if (target == 0) return true;

            _transformedInShimmer = true;
            InitializeFromNpcId(target, _world, _worldCtrl, _player, _manager.GetNpcFrames(target), _manager);
            DustManager.SpawnColorBurst(Center, new Color(0.84f, 0.58f, 1f), 14);
            SoundManager.Play("Item_176", 0.65f, 0.06f);
            return true;
        }

        private static bool IsLavaImmuneNpc(int npcId) => npcId is NPCID.LavaSlime or NPCID.FireImp or
            NPCID.Hellbat or NPCID.Lavabat or NPCID.Demon or NPCID.VoodooDemon or NPCID.RedDevil or NPCID.WallofFlesh or
            NPCID.WallofFleshEye or NPCID.TheHungry or NPCID.TheHungryII or NPCID.BoneSerpentHead or
            NPCID.BoneSerpentBody or NPCID.BoneSerpentTail or NPCID.HellArmoredBones or NPCID.HellArmoredBonesMace or
            NPCID.HellArmoredBonesSpikeShield or NPCID.HellArmoredBonesSword or NPCID.Lavafly or
            NPCID.HellButterfly or NPCID.MagmaSnail or NPCID.DemonTaxCollector;

        private float NpcLiquidTravelScale()
        {
            if (_npcLiquidContacts == 0 || (_aiStyle == 16 && (_npcLiquidContacts & (1 << LiquidSim.LiquidWater)) != 0))
                return 1f;
            return (_npcLiquidContacts & (1 << LiquidSim.LiquidHoney)) != 0 ? 0.25f : 0.5f;
        }

        private void ApplySlimeBuoyancy(float dt)
        {
            if (_aiStyle != 1 || (_npcLiquidContacts & (1 << LiquidSim.LiquidWater)) == 0) return;

            if (_vel.y < -2f * TerrariaPhysics.VelocityScale)
                _vel.y *= Mathf.Pow(0.9f, dt * TerrariaPhysics.TicksPerSecond);

            _vel.y = Mathf.Min(4f * TerrariaPhysics.VelocityScale, _vel.y + 0.5f * TerrariaPhysics.AccelScale * dt);
            _grounded = false;
        }

        // The 1.4.5.6.4 transform table maps the same destination for whole groups.
        private static int GetShimmerNpcType(int npcId) => npcId switch
        {
            NPCID.Zombie or NPCID.SlimedZombie or NPCID.SwampZombie or NPCID.TorchZombie => NPCID.Skeleton,
            NPCID.BaldZombie or NPCID.TwiggyZombie => NPCID.MisassembledSkeleton,
            NPCID.PincushionZombie => NPCID.HeadacheSkeleton,
            NPCID.FemaleZombie => NPCID.PantlessSkeleton,
            NPCID.BlueSlime or NPCID.SlimeMasked or NPCID.SlimeRibbonGreen or NPCID.SlimeRibbonRed or
                NPCID.SlimeRibbonYellow or NPCID.SlimeRibbonWhite or NPCID.UmbrellaSlime or NPCID.ToxicSludge or
                NPCID.MotherSlime or NPCID.IceSlime or NPCID.SpikedIceSlime or NPCID.SandSlime or
                NPCID.SpikedJungleSlime or NPCID.CorruptSlime or NPCID.Crimslime or NPCID.IlluminantSlime or
                NPCID.Slimer => NPCID.ShimmerSlime,
            NPCID.ArmedTorchZombie or NPCID.ArmedZombie or NPCID.ArmedZombieSlimed or NPCID.ArmedZombieSwamp => NPCID.BoneThrowingSkeleton,
            NPCID.ArmedZombieCenx => NPCID.BoneThrowingSkeleton4,
            NPCID.ArmedZombiePincussion => NPCID.BoneThrowingSkeleton2,
            NPCID.ArmedZombieTwiggy => NPCID.BoneThrowingSkeleton3,
            NPCID.ExplosiveBunny or NPCID.Bird or NPCID.BirdBlue or NPCID.BirdRed or NPCID.Toucan or
                NPCID.BlueMacaw or NPCID.ScarletMacaw or NPCID.GrayCockatiel or NPCID.YellowCockatiel or NPCID.Duck
                or NPCID.Duck2 or NPCID.DuckWhite or NPCID.DuckWhite2 or NPCID.Grebe or NPCID.Grebe2 or
                NPCID.Seagull or NPCID.Seagull2 or NPCID.Owl or NPCID.OwlMimic or NPCID.Penguin or
                NPCID.PenguinBlack or NPCID.Bunny or NPCID.BunnySlimed or NPCID.BunnyXmas or NPCID.PartyBunny or
                NPCID.Squirrel or NPCID.SquirrelRed or NPCID.Goldfish or NPCID.Pupfish or NPCID.Dolphin or
                NPCID.SeaTurtle or NPCID.Seahorse or NPCID.Pufferfish or NPCID.Frog or NPCID.BoundTownSlimeYellow or
                NPCID.EnchantedNightcrawler or NPCID.LadyBug or NPCID.LightningBug or NPCID.Firefly or NPCID.Turtle
                or NPCID.TurtleJungle or NPCID.Lavafly or NPCID.HellButterfly or NPCID.MagmaSnail or
                NPCID.FairyCritterBlue or NPCID.FairyCritterGreen or NPCID.FairyCritterPink or NPCID.BlackDragonfly
                or NPCID.BlueDragonfly or NPCID.YellowDragonfly or NPCID.GreenDragonfly or NPCID.OrangeDragonfly or
                NPCID.RedDragonfly or NPCID.Worm or NPCID.Grasshopper or NPCID.Maggot or NPCID.Snail or
                NPCID.GlowingSnail or NPCID.Scorpion or NPCID.ScorpionBlack or NPCID.Mouse or NPCID.Rat or
                NPCID.WaterStrider or NPCID.Buggy or NPCID.Sluggy or NPCID.Grubby or NPCID.Stinkbug or
                NPCID.Butterfly or NPCID.EmpressButterfly or NPCID.TruffleWorm or NPCID.GoldBird or NPCID.GoldBunny
                or NPCID.GoldButterfly or NPCID.GoldDragonfly or NPCID.GoldFrog or NPCID.GoldGoldfish or
                NPCID.GoldGrasshopper or NPCID.GoldLadyBug or NPCID.GoldMouse or NPCID.GoldSeahorse or
                NPCID.SquirrelGold or NPCID.GoldWaterStrider => NPCID.Shimmerfly,
            _ => 0
        };
    }
}
