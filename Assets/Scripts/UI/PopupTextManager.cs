using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.UI
{
    /// <summary>
    /// Vanilla-aligned world-space floating text manager covering both:
    /// - Terraria.PopupText: item pickup / coin rollup / reforge text colored by rarity
    /// - Terraria.CombatText: damage / crit / player hurt / heal life / heal mana numbers with gravity arc &amp; scale pop.
    /// </summary>
    public class PopupTextManager : MonoBehaviour
    {
        private class ActivePopup
        {
            public GameObject Go;
            public TextMesh Mesh;
            public int ItemId;
            public int Stack;
            public long CoinValueCopper;
            public bool IsCoin;
            public string BaseName;
            public Color BaseColor;
            public float Life;
            public float MaxLife;
            public Vector3 WorldPos;
        }

        private class ActiveCombatText
        {
            public GameObject Go;
            public TextMesh Mesh;
            public Color BaseColor;
            public Vector3 WorldPos;
            public Vector2 Vel;
            public float Life;
            public float MaxLife;
            public float BaseScale;
            public bool IsCrit;
        }

        public static PopupTextManager Instance { get; private set; }

        private readonly List<ActivePopup> _active = new List<ActivePopup>(16);
        private readonly List<ActiveCombatText> _combat = new List<ActiveCombatText>(24);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private static PopupTextManager EnsureInstance()
        {
            if (Instance == null)
            {
                var go = new GameObject("PopupTextManager");
                Instance = go.AddComponent<PopupTextManager>();
            }
            return Instance;
        }

        public static void SpawnPickup(int itemId, int addedStack, Vector2 worldPos)
        {
            if (itemId <= 0 || addedStack <= 0) return;
            EnsureInstance().SpawnInternal(itemId, addedStack, worldPos);
        }

        public static void SpawnCombatDamage(int amount, bool isCrit, Vector2 worldPos)
        {
            if (amount <= 0) return;
            Color col = isCrit
                ? new Color(1.00f, 0.18f, 0.10f, 1f)  // Vanilla DamagedHostileCrit bright red-orange
                : new Color(1.00f, 0.47f, 0.12f, 1f); // Vanilla DamagedHostile orange
            EnsureInstance().SpawnCombatInternal(amount.ToString(), col, worldPos, isCrit);
        }

        public static void SpawnCombatPlayerHurt(int amount, Vector2 worldPos)
        {
            if (amount <= 0) return;
            Color col = new Color(1.00f, 0.24f, 0.16f, 1f); // Vanilla DamagedFriendly red
            EnsureInstance().SpawnCombatInternal(amount.ToString(), col, worldPos, isCrit: false);
        }

        public static void SpawnCombatHeal(int amount, Vector2 worldPos)
        {
            if (amount <= 0) return;
            Color col = new Color(0.39f, 1.00f, 0.39f, 1f); // Vanilla HealLife bright green
            EnsureInstance().SpawnCombatInternal(amount.ToString(), col, worldPos, isCrit: false);
        }

        public static void SpawnCombatMana(int amount, Vector2 worldPos)
        {
            if (amount <= 0) return;
            Color col = new Color(0.31f, 0.63f, 1.00f, 1f); // Vanilla HealMana bright blue
            EnsureInstance().SpawnCombatInternal(amount.ToString(), col, worldPos, isCrit: false);
        }

        private void SpawnCombatInternal(string text, Color col, Vector2 worldPos, bool isCrit)
        {
            var go = new GameObject("CombatText");
            go.transform.SetParent(transform, false);
            var tm = go.AddComponent<TextMesh>();
            tm.fontSize = isCrit ? 32 : 24;
            tm.characterSize = isCrit ? 0.11f : 0.095f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = col;
            tm.text = text;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) { mr.sortingLayerName = "LiquidFront"; mr.sortingOrder = 45; }

            Vector3 spawnPos = new Vector3(
                worldPos.x + Random.Range(-0.45f, 0.45f),
                worldPos.y + Random.Range(0.25f, 0.65f),
                -0.5f);
            go.transform.position = spawnPos;

            float life = isCrit ? 1.15f : 0.85f;
            _combat.Add(new ActiveCombatText
            {
                Go = go,
                Mesh = tm,
                BaseColor = col,
                WorldPos = spawnPos,
                Vel = new Vector2(Random.Range(-1.8f, 1.8f), isCrit ? 6.8f : 5.2f),
                Life = life,
                MaxLife = life,
                BaseScale = isCrit ? 1.25f : 1.0f,
                IsCrit = isCrit
            });
        }

        private static long GetCoinUnitCopper(int itemId)
        {
            switch (itemId)
            {
                case ItemID.CopperCoin: return 1L;
                case ItemID.SilverCoin: return 100L;
                case ItemID.GoldCoin: return 10000L;
                case ItemID.PlatinumCoin: return 1000000L;
                default: return 0L;
            }
        }

        private static Color GetCoinColor(long totalCopper)
        {
            if (totalCopper >= 1000000L) return new Color(0.86f, 0.86f, 0.78f);
            if (totalCopper >= 10000L) return new Color(0.88f, 0.79f, 0.36f);
            if (totalCopper >= 100L) return new Color(0.71f, 0.75f, 0.75f);
            return new Color(0.96f, 0.65f, 0.42f);
        }

        private void SpawnInternal(int itemId, int addedStack, Vector2 worldPos)
        {
            long coinUnit = GetCoinUnitCopper(itemId);
            bool isCoin = coinUnit > 0L;

            // Merge coins across denominations (vanilla AddToCoinValue) or same itemId
            for (int i = 0; i < _active.Count; i++)
            {
                var p = _active[i];
                if (p.Life <= 0.35f) continue;

                if (isCoin && p.IsCoin)
                {
                    p.CoinValueCopper += coinUnit * addedStack;
                    p.Life = p.MaxLife;
                    p.BaseColor = GetCoinColor(p.CoinValueCopper);
                    p.WorldPos = new Vector3(worldPos.x, Mathf.Max(p.WorldPos.y, worldPos.y + 1.4f), -0.4f);
                    p.Mesh.text = InventoryModel.FormatCoins(p.CoinValueCopper);
                    p.Mesh.color = p.BaseColor;
                    return;
                }
                if (!isCoin && !p.IsCoin && p.ItemId == itemId)
                {
                    p.Stack += addedStack;
                    p.Life = p.MaxLife;
                    p.WorldPos = new Vector3(worldPos.x, Mathf.Max(p.WorldPos.y, worldPos.y + 1.4f), -0.4f);
                    p.Mesh.text = p.Stack > 1 ? $"{p.BaseName} ({p.Stack})" : p.BaseName;
                    return;
                }
            }

            string name = $"Item #{itemId}";
            int rare = 0;
            if (GameDataRegistry.IsInitialized && GameDataRegistry.Items != null && GameDataRegistry.Items.TryGet(itemId, out var def))
            {
                name = !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : (!string.IsNullOrEmpty(def.nameEn) ? def.nameEn : def.internalName);
                rare = def.rare;
            }

            long totalCopper = isCoin ? coinUnit * addedStack : 0L;
            Color col = isCoin ? GetCoinColor(totalCopper) : GetRarityColor(rare);
            string display = isCoin
                ? InventoryModel.FormatCoins(totalCopper)
                : (addedStack > 1 ? $"{name} ({addedStack})" : name);

            var go = new GameObject($"Popup_{itemId}");
            go.transform.SetParent(transform, false);
            var tm = go.AddComponent<TextMesh>();
            tm.fontSize = 26;
            tm.characterSize = 0.085f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = col;
            tm.text = display;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) { mr.sortingLayerName = "LiquidFront"; mr.sortingOrder = 40; }

            Vector3 spawnPos = new Vector3(worldPos.x, worldPos.y + 1.4f + _active.Count * 0.45f, -0.4f);
            go.transform.position = spawnPos;

            _active.Add(new ActivePopup
            {
                Go = go,
                Mesh = tm,
                ItemId = itemId,
                Stack = addedStack,
                CoinValueCopper = totalCopper,
                IsCoin = isCoin,
                BaseName = name,
                BaseColor = col,
                Life = 1.6f,
                MaxLife = 1.6f,
                WorldPos = spawnPos
            });
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var p = _active[i];
                p.Life -= dt;
                if (p.Life <= 0f)
                {
                    if (p.Go != null) Destroy(p.Go);
                    _active.RemoveAt(i);
                    continue;
                }

                float t = 1f - (p.Life / p.MaxLife);
                p.WorldPos.y += dt * Mathf.Lerp(2.4f, 0.25f, t);
                if (p.Go != null)
                    p.Go.transform.position = p.WorldPos;
                if (p.Mesh != null)
                {
                    Color c = p.BaseColor;
                    c.a = p.Life < 0.45f ? Mathf.Clamp01(p.Life / 0.45f) : 1f;
                    p.Mesh.color = c;
                }
            }

            for (int i = _combat.Count - 1; i >= 0; i--)
            {
                var ct = _combat[i];
                ct.Life -= dt;
                if (ct.Life <= 0f)
                {
                    if (ct.Go != null) Destroy(ct.Go);
                    _combat.RemoveAt(i);
                    continue;
                }

                // Vanilla CombatText ballistic arc + initial bounce scale
                ct.Vel.x *= Mathf.Pow(0.92f, dt * 60f);
                ct.Vel.y -= 14.5f * dt;
                ct.WorldPos.x += ct.Vel.x * dt;
                ct.WorldPos.y += ct.Vel.y * dt;

                float elapsed = ct.MaxLife - ct.Life;
                float pop = elapsed < 0.14f
                    ? Mathf.Lerp(0.6f, ct.BaseScale * 1.18f, elapsed / 0.14f)
                    : Mathf.Lerp(ct.BaseScale * 1.18f, ct.BaseScale, Mathf.Clamp01((elapsed - 0.14f) / 0.22f));

                if (ct.Go != null)
                {
                    ct.Go.transform.position = ct.WorldPos;
                    ct.Go.transform.localScale = Vector3.one * pop;
                }
                if (ct.Mesh != null)
                {
                    Color c = ct.BaseColor;
                    c.a = ct.Life < 0.30f ? Mathf.Clamp01(ct.Life / 0.30f) : 1f;
                    ct.Mesh.color = c;
                }
            }
        }

        private static Color GetRarityColor(int rare)
        {
            switch (rare)
            {
                case -1: return new Color(0.55f, 0.55f, 0.58f);
                case 1: return new Color(0.59f, 0.59f, 1.00f);
                case 2: return new Color(0.59f, 1.00f, 0.59f);
                case 3: return new Color(1.00f, 0.78f, 0.59f);
                case 4: return new Color(1.00f, 0.59f, 0.59f);
                case 5: return new Color(1.00f, 0.59f, 1.00f);
                case 6: return new Color(0.82f, 0.63f, 1.00f);
                case 7: return new Color(0.59f, 1.00f, 0.04f);
                case 8: return new Color(1.00f, 1.00f, 0.04f);
                case 9: return new Color(0.02f, 0.78f, 1.00f);
                case 10: return new Color(1.00f, 0.16f, 0.39f);
                case 11: return new Color(0.71f, 0.16f, 1.00f);
                default: return Color.white;
            }
        }
    }
}
