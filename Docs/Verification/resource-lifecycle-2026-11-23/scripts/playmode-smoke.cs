using System;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using TerrariaMod.Core;
using TerrariaMod.UI;
using TerrariaMod.Player;
using TerrariaMod.Combat;
using TerrariaMod.World;
using TerrariaMod.ID;

void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
var hud = UnityEngine.Object.FindAnyObjectByType<GameHUD>();
var actualPlayer = UnityEngine.Object.FindAnyObjectByType<PlayerController2D>();
var enemies = UnityEngine.Object.FindAnyObjectByType<EnemyManager>();
Require(Application.isPlaying && bootstrap != null && hud != null, "PlayableLoop must be running.");
Require(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(hud)) == "Assets/Scripts/UI/GameHUD.cs", "HUD component binding moved.");
Require(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(actualPlayer)) == "Assets/Scripts/Player/PlayerController2D.cs", "Player component binding moved.");
Require(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(bootstrap.ActiveInteraction)) == "Assets/Scripts/Player/PlayerInteraction.cs", "Interaction component binding moved.");
enemies.AutoSpawnEnabled = false;
enemies.ClearAllEnemies();
object Read(string name) => typeof(GameHUD).GetField(name, flags).GetValue(hud);
void Call(string name, params object[] args) => typeof(GameHUD).GetMethod(name, flags).Invoke(hud, args);
if (!(bool)Read("_bagOpen")) Call("ToggleBag");
Require(((GameObject)Read("_bagPanel")).activeSelf && ((GameObject)Read("_craftingPanel")).activeSelf && ((GameObject)Read("_equipPanel")).activeSelf,
    "Bag, crafting or equipment panel did not open.");
Call("RefreshCrafting", true);
Require(bootstrap.ActiveWorld.Chests.Count > 0, "Acceptance world needs a chest.");
hud.OpenChest(bootstrap.ActiveWorld.Chests[0]);
Require(((GameObject)Read("_chestPanel")).activeSelf, "Chest panel did not open.");
hud.CloseChest();
Require(!((GameObject)Read("_chestPanel")).activeSelf, "Chest panel did not close.");
var npc = UnityEngine.Object.FindAnyObjectByType<TownNpcEntity>();
Require(npc != null, "Acceptance world needs a town NPC.");
Call("OpenNpcDialogue", npc);
Require(((GameObject)Read("_npcPanel")).activeSelf, "NPC dialogue did not open.");
Call("CloseNpcDialogue");
Require(!((GameObject)Read("_npcPanel")).activeSelf, "NPC dialogue did not close.");

var probe = new GameObject("PartialMovementProbe");
float distance = 0, jump = 0;
try
{
    var world = new WorldMap(32, 64) { SpawnX = 8, SpawnY = 31 };
    for (int x = 0; x < 32; x++) { world.SetTile(x, 32, TileID.Dirt); world.SetTile(x, 33, TileID.Dirt); }
    var player = probe.AddComponent<PlayerController2D>();
    player.Initialize(world, null, null);
    var step = typeof(PlayerController2D).GetMethod("UpdateMovement", flags);
    void Tick() => step.Invoke(player, new object[] { 1f / 60f });
    for (int i = 0; i < 60; i++) Tick();
    Require(player.IsGrounded, "Probe did not settle on its test floor.");
    float x0 = player.transform.position.x;
    player.SetVirtualMove(1);
    for (int i = 0; i < 30; i++) Tick();
    distance = player.transform.position.x - x0;
    Require(distance > 0.5f, "Player did not move right.");
    player.SetVirtualMove(0);
    float y0 = player.transform.position.y;
    typeof(PlayerController2D).GetField("_pendingSpaceDown", flags).SetValue(player, true);
    player.SetVirtualJump(true);
    Tick();
    typeof(PlayerController2D).GetField("_pendingSpaceDown", flags).SetValue(player, false);
    for (int i = 0; i < 12; i++) Tick();
    jump = player.transform.position.y - y0;
    Require(jump > 0.5f, "Player did not jump.");
    int defense = player.GetDefense();
    player.AddBuff(BuffID.Ironskin, 5f);
    Require(player.GetDefense() == defense + 8 && player.HasBuff(BuffID.Ironskin), "Buff stats did not update.");
    player.ClearBuff(0);
    Require(!player.HasBuff(BuffID.Ironskin), "Buff did not clear.");
}
finally { UnityEngine.Object.Destroy(probe); }
Debug.Log($"[PartialRefactorSmoke] PASS: component bindings, bag/crafting/equipment, chest, NPC dialogue; movement={distance:F3}, jump={jump:F3}, buff add/remove.");
return new { passed = true, distance, jump, frame = Time.frameCount };
