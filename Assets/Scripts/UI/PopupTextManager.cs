using System.Collections.Generic;
using TerrariaMod.Data;
using UnityEngine;

namespace TerrariaMod.UI
{
    /// <summary>
    /// Vanilla-aligned world-space floating pickup text (Terraria.PopupText):
    /// displays item name + merged stack count colored by rarity above the player.
    /// </summary>
    public class PopupTextManager : MonoBehaviour
    {
        private class ActivePopup
        {
            public GameObject Go;
            public TextMesh Mesh;
            public int ItemId;
            public int Stack;
            public string BaseName;
            public Color BaseColor;
            public float Life;
            public float MaxLife;
            public Vector3 WorldPos;
        }

        public static PopupTextManager Instance { get; private set; }

        private readonly List<ActivePopup> _active = new List<ActivePopup>(16);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public static void SpawnPickup(int itemId, int addedStack, Vector2 worldPos)
        {
            if (itemId <= 0 || addedStack <= 0) return;
            if (Instance == null)
            {
                var go = new GameObject("PopupTextManager");
                Instance = go.AddComponent<PopupTextManager>();
            }
            Instance.SpawnInternal(itemId, addedStack, worldPos);
        }

        private void SpawnInternal(int itemId, int addedStack, Vector2 worldPos)
        {
            // Merge into recent popup of the same itemId
            for (int i = 0; i < _active.Count; i++)
            {
                var p = _active[i];
                if (p.ItemId == itemId && p.Life > 0.35f)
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

            Color col = GetRarityColor(rare);
            var go = new GameObject($"Popup_{itemId}");
            go.transform.SetParent(transform, false);
            var tm = go.AddComponent<TextMesh>();
            tm.fontSize = 26;
            tm.characterSize = 0.085f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = col;
            tm.text = addedStack > 1 ? $"{name} ({addedStack})" : name;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 40;

            Vector3 spawnPos = new Vector3(worldPos.x, worldPos.y + 1.4f + _active.Count * 0.45f, -0.4f);
            go.transform.position = spawnPos;

            _active.Add(new ActivePopup
            {
                Go = go,
                Mesh = tm,
                ItemId = itemId,
                Stack = addedStack,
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
