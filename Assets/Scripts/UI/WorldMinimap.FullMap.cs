using System;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class WorldMinimap
    {
        private Sprite _slicedChatSp;
        private GameObject _fullPanel;
        private RectTransform _fullViewportRt;
        private Vector2 _lastFullViewportSize;
        private RawImage _fullImage;
        private Text _fullStatsText;
        private RectTransform _fullPlayerDot;
        private RectTransform _fullBossDot;
        private RectTransform _fullSpawnDot;
        private Transform _fullDockContainer;
        private Transform _fullMapOverlayParent;
        private bool _fullOpen;
        private int _fullMapClosedFrame = -1;
        private bool _fullPreviewAll;
        private float _fullMapZoom = 1f;
        private Vector2 _fullMapCenterUV = new Vector2(0.5f, 0.5f);

        public bool IsFullMapOpen => _fullOpen;
        internal bool IsHandlingZoom => _fullOpen || _fullMapClosedFrame == Time.frameCount;

        public void OpenFullMapWithPreview()
        {
            if (_fullPanel == null) return;
            _fullPreviewAll = true;
            RefreshFullMapPixels();
            OpenFullMap();
        }

        public void CloseFullMap()
        {
            if (_fullOpen) _fullMapClosedFrame = Time.frameCount;
            _fullOpen = false;
            if (_fullPanel != null)
                _fullPanel.SetActive(false);
            _fullMapZoom = 1f;
            _fullMapCenterUV = new Vector2(0.5f, 0.5f);
            ApplyFullMapViewport();
        }

        public void ToggleFullMap()
        {
            if (_fullOpen)
                CloseFullMap();
            else if (_fullMapClosedFrame != Time.frameCount)
                OpenFullMap();
        }

        private void OpenFullMap()
        {
            if (_fullPanel == null) return;
            _fullOpen = true;
            _fullPanel.SetActive(true);
            Canvas.ForceUpdateCanvases();
            ApplyFullMapViewport();
            RefreshFullMarkers();
        }

        public void ResetFullMapView()
        {
            if (!_fullOpen) return;
            _fullMapZoom = 1f;
            _fullMapCenterUV = new Vector2(0.5f, 0.5f);
            ApplyFullMapViewport();
            RefreshFullMarkers();
        }

        private void ComputeFullMapMetrics(float zoom, out float mapW, out float mapH, out float uvW, out float uvH)
        {
            float vpW = 1100f;
            float vpH = 540f;
            if (_fullViewportRt != null)
            {
                Rect r = _fullViewportRt.rect;
                if (r.width > 10f && r.height > 10f)
                {
                    vpW = r.width;
                    vpH = r.height;
                }
            }

            float worldW = _world != null ? Mathf.Max(1, _world.Width) : 4200f;
            float worldH = _world != null ? Mathf.Max(1, _world.Height) : 1200f;
            float worldAspect = worldW / worldH; // 3.5 for Small/Large, 3.556 for Medium
            float z = Mathf.Max(1f, zoom);

            // Preserve exact 1:1 square tile ratio at every zoom level:
            // At 1x, displays the authentic 3.5:1 vanilla scroll aspect ratio centered in the viewport.
            // When zoomed in, expands vertically up to vpH while keeping square tile pixels.
            if (vpW / vpH <= worldAspect)
            {
                uvW = 1f / z;
                float fullWorldHpx = (vpW / worldAspect) * z;
                mapW = vpW;
                mapH = Mathf.Min(vpH, fullWorldHpx);
                uvH = Mathf.Clamp01(mapH / Mathf.Max(1f, fullWorldHpx));
            }
            else
            {
                uvH = 1f / z;
                float fullWorldWpx = (vpH * worldAspect) * z;
                mapH = vpH;
                mapW = Mathf.Min(vpW, fullWorldWpx);
                uvW = Mathf.Clamp01(mapW / Mathf.Max(1f, fullWorldWpx));
            }
        }

        public void PanFullMap(Vector2 deltaUV)
        {
            if (!_fullOpen || _fullMapZoom <= 1.01f) return;
            ComputeFullMapMetrics(_fullMapZoom, out _, out _, out float uvW, out float uvH);
            float halfW = uvW * 0.5f;
            float halfH = uvH * 0.5f;
            _fullMapCenterUV.x = Mathf.Clamp(_fullMapCenterUV.x + deltaUV.x, halfW, 1f - halfW);
            _fullMapCenterUV.y = Mathf.Clamp(_fullMapCenterUV.y + deltaUV.y, halfH, 1f - halfH);
            ApplyFullMapViewport();
        }

        public void ZoomFullMap(float deltaZoom)
        {
            if (!_fullOpen) return;
            _fullMapZoom = Mathf.Clamp(_fullMapZoom + deltaZoom, 1f, 8f);
            ComputeFullMapMetrics(_fullMapZoom, out _, out _, out float uvW, out float uvH);
            float halfW = uvW * 0.5f;
            float halfH = uvH * 0.5f;
            _fullMapCenterUV.x = Mathf.Clamp(_fullMapCenterUV.x, halfW, 1f - halfW);
            _fullMapCenterUV.y = Mathf.Clamp(_fullMapCenterUV.y, halfH, 1f - halfH);
            ApplyFullMapViewport();
        }

        public void ZoomFullMapAtScreenPoint(float zoomFactor, Vector2 screenPos)
        {
            if (!_fullOpen || _fullImage == null || zoomFactor <= 0f) return;
            float prevZoom = _fullMapZoom;
            float nextZoom = Mathf.Clamp(prevZoom * zoomFactor, 1f, 8f);
            if (Mathf.Abs(nextZoom - prevZoom) < 0.0005f) return;

            var rt = _fullImage.rectTransform;
            Canvas canvas = _fullImage.canvas;
            Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPos, cam, out Vector2 local))
            {
                Rect rect = rt.rect;
                if (rect.width > 1f && rect.height > 1f)
                {
                    float nx = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
                    float ny = Mathf.Clamp01((local.y - rect.yMin) / rect.height);
                    Rect prevUv = _fullImage.uvRect;
                    float anchorU = prevUv.x + nx * prevUv.width;
                    float anchorV = prevUv.y + ny * prevUv.height;

                    ComputeFullMapMetrics(nextZoom, out _, out _, out float newUvW, out float newUvH);
                    float newUvX = anchorU - nx * newUvW;
                    float newUvY = anchorV - ny * newUvH;
                    _fullMapZoom = nextZoom;
                    float halfW = newUvW * 0.5f;
                    float halfH = newUvH * 0.5f;
                    _fullMapCenterUV.x = Mathf.Clamp(newUvX + halfW, halfW, 1f - halfW);
                    _fullMapCenterUV.y = Mathf.Clamp(newUvY + halfH, halfH, 1f - halfH);
                    ApplyFullMapViewport();
                    return;
                }
            }

            _fullMapZoom = nextZoom;
            ComputeFullMapMetrics(_fullMapZoom, out _, out _, out float fbW, out float fbH);
            _fullMapCenterUV.x = Mathf.Clamp(_fullMapCenterUV.x, fbW * 0.5f, 1f - fbW * 0.5f);
            _fullMapCenterUV.y = Mathf.Clamp(_fullMapCenterUV.y, fbH * 0.5f, 1f - fbH * 0.5f);
            ApplyFullMapViewport();
        }

        private void ApplyFullMapViewport()
        {
            if (_fullImage == null) return;
            ComputeFullMapMetrics(_fullMapZoom, out float mapW, out float mapH, out float uvW, out float uvH);
            var rt = _fullImage.rectTransform;
            rt.sizeDelta = new Vector2(mapW, mapH);
            if (_fullViewportRt != null)
                _lastFullViewportSize = _fullViewportRt.rect.size;

            float x = Mathf.Clamp(_fullMapCenterUV.x - uvW * 0.5f, 0f, 1f - uvW);
            float y = Mathf.Clamp(_fullMapCenterUV.y - uvH * 0.5f, 0f, 1f - uvH);
            _fullImage.uvRect = new Rect(x, y, uvW, uvH);
        }

        public void ToggleFullWorldPreview()
        {
            _fullPreviewAll = !_fullPreviewAll;
            RefreshFullMapPixels();
            RefreshFullMarkers();
        }

        private void RefreshFullMapPixels()
        {
            if (_world == null || _mapTex == null || _pixels == null) return;
            Color32 fog = new Color32(10, 13, 20, 225);
            for (int ty = 0; ty < _world.Height; ty++)
            {
                int texY = _world.Height - 1 - ty;
                int rowOffset = texY * _world.Width;
                for (int tx = 0; tx < _world.Width; tx++)
                {
                    int wIdx = _world.Index(tx, ty);
                    int pIdx = rowOffset + tx;
                    _pixels[pIdx] = (_fullPreviewAll || _explored[wIdx])
                        ? SampleTileMapColor(tx, ty, wIdx)
                        : fog;
                }
            }
            _mapTex.SetPixels32(_pixels);
            _mapTex.Apply(false);
        }

        private void HandleFullMapNavigation(float dt)
        {
            if (_fullViewportRt != null && (_fullViewportRt.rect.size - _lastFullViewportSize).sqrMagnitude > 1f)
                ApplyFullMapViewport();

            // Zoom via +/- keys, mouse wheel (cursor-anchored), or Gamepad LT/RT
            float zoomDelta = 0f;
            if (TerrariaInput.GetAction(InputActionId.ViewZoomIn)) zoomDelta += 2.2f * dt;
            if (TerrariaInput.GetAction(InputActionId.ViewZoomOut)) zoomDelta -= 2.2f * dt;
            var gp = Gamepad.current;
            if (gp != null)
            {
                float rt = gp.rightTrigger.ReadValue();
                float lt = gp.leftTrigger.ReadValue();
                if (rt > 0.2f) zoomDelta += rt * 2.5f * dt;
                if (lt > 0.2f) zoomDelta -= lt * 2.5f * dt;
            }
            if (Mathf.Abs(zoomDelta) > 0.0005f)
                ZoomFullMap(zoomDelta);

            float wheel = TerrariaInput.MouseScrollDeltaY;
            if (Mathf.Abs(wheel) > 0.05f && _fullImage != null)
            {
                Vector2 cursorPos = Mouse.current != null
                    ? Mouse.current.position.ReadValue()
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                Canvas canvas = _fullImage.canvas;
                Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
                var hitRt = _fullViewportRt != null ? _fullViewportRt : _fullImage.rectTransform;
                if (RectTransformUtility.RectangleContainsScreenPoint(hitRt, cursorPos, cam))
                {
                    // Normalize smooth trackpad / Magic Mouse deltas so zooming stays controlled on macOS
                    float normalizedWheel = Mathf.Abs(wheel) > 1.5f ? Mathf.Sign(wheel) * Mathf.Min(1.5f, Mathf.Abs(wheel) * 0.15f) : wheel;
                    float factor = Mathf.Pow(1.14f, Mathf.Clamp(normalizedWheel, -1.5f, 1.5f));
                    ZoomFullMapAtScreenPoint(factor, cursorPos);
                }
            }

            // Pan when zoomed in via MoveAxis (Left Stick / WASD) or single-finger touch drag
            if (_fullMapZoom > 1.01f)
            {
                float mx = TerrariaInput.MoveAxisX;
                float my = TerrariaInput.MoveAxisY;
                if (Mathf.Abs(mx) > 0.15f || Mathf.Abs(my) > 0.15f)
                {
                    float speed = (0.45f / _fullMapZoom) * dt;
                    PanFullMap(new Vector2(mx * speed, my * speed));
                }

                var ts = Touchscreen.current;
                if (ts != null)
                {
                    int activeTouches = 0;
                    Vector2 deltaPx = Vector2.zero;
                    var touches = ts.touches;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        if (!touches[i].press.isPressed) continue;
                        activeTouches++;
                        if (activeTouches == 1)
                            deltaPx = touches[i].delta.ReadValue();
                    }
                    if (activeTouches == 1 && deltaPx.sqrMagnitude > 0.25f)
                    {
                        float denom = Mathf.Max(240f, Mathf.Min(Screen.width, Screen.height));
                        PanFullMap(new Vector2(-deltaPx.x / (denom * _fullMapZoom), -deltaPx.y / (denom * _fullMapZoom)));
                    }
                }
            }
        }

        private void RefreshFullMarkers()
        {
            if (_world == null) return;
            if (_fullStatsText != null)
            {
                float pct = _fullPreviewAll ? 100f : (_exploredCount * 100f) / Mathf.Max(1, _world.Width * _world.Height);
                string modeStr = _fullPreviewAll ? "[全图预览中]" : "[探索迷雾]";
                _fullStatsText.text = $"{_world.WorldName} ({_world.Width}×{_world.Height})  {modeStr} {pct:F1}%  (左键拖动浏览 / 单击传送 / 滚轮缩放 / M或Esc关闭)";
            }

            PlaceNormalizedDot(_fullPlayerDot, _player.Center.x, -_player.Center.y, visible: true);
            PlaceNormalizedDot(_fullSpawnDot, _world.SpawnX + 0.5f, _world.SpawnY, visible: true);
            for (int i = 0; i < _landmarks.Count; i++)
            {
                var lm = _landmarks[i];
                if (!lm.Available || lm.BadgeRt == null || lm.Key == "Spawn") continue;
                int idx = _world.Index(lm.SafeGroundTile.x, lm.SafeGroundTile.y);
                bool show = _fullPreviewAll || (_explored != null && idx >= 0 && idx < _explored.Length && _explored[idx]);
                PlaceNormalizedBadge(lm.BadgeRt, lm.SafeGroundTile.x + 0.5f, lm.SafeGroundTile.y, new Vector2(0f, 14f), show);
            }

            var boss = EnemyEntity.ActiveBoss;
            if (boss != null && boss.IsAlive)
                PlaceNormalizedDot(_fullBossDot, boss.Center.x, -boss.Center.y, visible: true);
            else if (_fullBossDot != null)
                _fullBossDot.gameObject.SetActive(false);
        }

        private void PlaceNormalizedBadge(RectTransform badge, float tileX, float tileY, Vector2 pixelOffset, bool visible)
        {
            if (badge == null || _world == null) return;
            if (!visible) { badge.gameObject.SetActive(false); return; }
            Vector2 uv = MapTileToFullViewport(tileX, tileY);
            bool inView = uv.x >= 0f && uv.x <= 1f && uv.y >= 0f && uv.y <= 1f;
            badge.gameObject.SetActive(inView);
            if (!inView) return;
            badge.anchorMin = uv;
            badge.anchorMax = uv;
            badge.anchoredPosition = pixelOffset;
        }

        private void PlaceNormalizedDot(RectTransform dot, float tileX, float tileY, bool visible)
        {
            if (dot == null || _world == null) return;
            if (!visible) { dot.gameObject.SetActive(false); return; }
            Vector2 uv = MapTileToFullViewport(tileX, tileY);
            bool inView = uv.x >= 0f && uv.x <= 1f && uv.y >= 0f && uv.y <= 1f;
            dot.gameObject.SetActive(inView);
            if (!inView) return;
            dot.anchorMin = uv;
            dot.anchorMax = uv;
            dot.anchoredPosition = Vector2.zero;
        }

        private Vector2 MapTileToFullViewport(float tileX, float tileY)
        {
            float nx = Mathf.Clamp01(tileX / _world.Width);
            float ny = Mathf.Clamp01(1f - (tileY / _world.Height));
            if (_fullImage == null || _fullMapZoom <= 1.001f)
                return new Vector2(nx, ny);
            Rect r = _fullImage.uvRect;
            return new Vector2((nx - r.x) / Mathf.Max(0.001f, r.width), (ny - r.y) / Mathf.Max(0.001f, r.height));
        }

        private void BuildFullMapUI(Transform canvasRoot, Color panelBg, Color accentColor)
        {
            // Full-screen exploration map overlay
            _fullPanel = new GameObject("FullMapPanel", typeof(RectTransform), typeof(Image));
            _fullPanel.SetActive(false);
            _fullPanel.transform.SetParent(canvasRoot, false);
            var fRt = _fullPanel.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = new Vector2(48f, 48f);
            fRt.offsetMax = new Vector2(-48f, -48f);
            var fullBgImg = _fullPanel.GetComponent<Image>();
            if (_slicedChatSp == null)
                _slicedChatSp = _spriteAssets.LoadSlicedSpriteAsset(_catalog, "Chat_Back", "Assets/Sprites/UI/Chat_Back.png", new Vector4(8f, 8f, 8f, 8f));
            if (_slicedChatSp != null)
            {
                fullBgImg.sprite = _slicedChatSp;
                fullBgImg.type = Image.Type.Sliced;
                fullBgImg.color = new Color(0.75f, 0.80f, 0.94f, 0.96f);
            }
            else
            {
                fullBgImg.color = panelBg;
            }

            var viewportGo = new GameObject("FullMapViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(_fullPanel.transform, false);
            _fullViewportRt = viewportGo.GetComponent<RectTransform>();
            _fullViewportRt.anchorMin = Vector2.zero;
            _fullViewportRt.anchorMax = Vector2.one;
            _fullViewportRt.offsetMin = new Vector2(10f, 44f);
            _fullViewportRt.offsetMax = new Vector2(-10f, -38f);
            var vpBg = viewportGo.GetComponent<Image>();
            vpBg.color = new Color(0.03f, 0.04f, 0.07f, 0.96f);
            vpBg.raycastTarget = false;

            var fullRawGo = new GameObject("FullMapImg", typeof(RectTransform), typeof(RawImage), typeof(FullMapClickReceiver));
            fullRawGo.transform.SetParent(viewportGo.transform, false);
            var frRt = fullRawGo.GetComponent<RectTransform>();
            frRt.anchorMin = new Vector2(0.5f, 0.5f);
            frRt.anchorMax = new Vector2(0.5f, 0.5f);
            frRt.pivot = new Vector2(0.5f, 0.5f);
            frRt.anchoredPosition = Vector2.zero;
            _fullImage = fullRawGo.GetComponent<RawImage>();
            _fullImage.texture = _mapTex;
            var mapReceiver = fullRawGo.GetComponent<FullMapClickReceiver>();
            mapReceiver.OnMapClick = OnFullMapClicked;
            mapReceiver.OnMapDrag = OnFullMapDragged;
            _fullMapOverlayParent = fullRawGo.transform;

            var titleGo = new GameObject("FullMapStats", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(_fullPanel.transform, false);
            var tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 1f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0f, 1f);
            tRt.offsetMin = new Vector2(14f, -32f);
            tRt.offsetMax = new Vector2(-296f, -6f);
            _fullStatsText = titleGo.GetComponent<Text>();
            _fullStatsText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _fullStatsText.fontSize = 13;
            _fullStatsText.color = accentColor;
            _fullStatsText.alignment = TextAnchor.MiddleLeft;

            CreateFullMapActionBtn("FullMapZoomOutBtn", _fullPanel.transform, new Vector2(-264f, -7f), 24f, "-", () => ZoomFullMap(-0.75f));
            CreateFullMapActionBtn("FullMapZoomResetBtn", _fullPanel.transform, new Vector2(-228f, -7f), 32f, "1x", ResetFullMapView);
            CreateFullMapActionBtn("FullMapZoomInBtn", _fullPanel.transform, new Vector2(-200f, -7f), 24f, "+", () => ZoomFullMap(0.75f));

            var previewBtnGo = new GameObject("PreviewAllBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            previewBtnGo.transform.SetParent(_fullPanel.transform, false);
            var pbRt = previewBtnGo.GetComponent<RectTransform>();
            pbRt.anchorMin = new Vector2(1f, 1f);
            pbRt.anchorMax = new Vector2(1f, 1f);
            pbRt.pivot = new Vector2(1f, 1f);
            pbRt.anchoredPosition = new Vector2(-84f, -6f);
            pbRt.sizeDelta = new Vector2(110f, 26f);
            previewBtnGo.GetComponent<Image>().color = new Color(0.22f, 0.30f, 0.48f, 0.95f);
            previewBtnGo.GetComponent<Button>().onClick.AddListener(ToggleFullWorldPreview);
            var pbTxtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            pbTxtGo.transform.SetParent(previewBtnGo.transform, false);
            var pbTxtRt = pbTxtGo.GetComponent<RectTransform>();
            pbTxtRt.anchorMin = Vector2.zero; pbTxtRt.anchorMax = Vector2.one;
            pbTxtRt.offsetMin = Vector2.zero; pbTxtRt.offsetMax = Vector2.zero;
            var pbTxt = pbTxtGo.GetComponent<Text>();
            pbTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            pbTxt.fontSize = 12;
            pbTxt.color = Color.white;
            pbTxt.alignment = TextAnchor.MiddleCenter;
            pbTxt.text = "切换全图预览";
            pbTxt.raycastTarget = false;

            CreateFullMapActionBtn("CloseFullMapBtn", _fullPanel.transform, new Vector2(-12f, -7f), 64f, "× 关闭", CloseFullMap);

            // Bottom quick-teleport dock bar (auto-spaced, zero overlap)
            var dockGo = new GameObject("LandmarkTeleportDock", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            dockGo.transform.SetParent(_fullPanel.transform, false);
            var dockRt = dockGo.GetComponent<RectTransform>();
            dockRt.anchorMin = new Vector2(0f, 0f);
            dockRt.anchorMax = new Vector2(1f, 0f);
            dockRt.pivot = new Vector2(0.5f, 0f);
            dockRt.offsetMin = new Vector2(10f, 8f);
            dockRt.offsetMax = new Vector2(-10f, 38f);
            dockGo.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.20f, 0.92f);
            var hlg = dockGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(8, 8, 3, 3);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            _fullDockContainer = dockGo.transform;

            _fullSpawnDot = CreateMarker("SpawnDot", fullRawGo.transform, _spawnIconSp, Color.white, _spawnIconSp != null ? 16f : 8f);
            _fullPlayerDot = CreateMarker("PlayerDot", fullRawGo.transform, _guideHeadSp, Color.white, _guideHeadSp != null ? 18f : 10f);
            _fullBossDot = CreateMarker("BossDot", fullRawGo.transform, _bossHeadSp, Color.white, _bossHeadSp != null ? 20f : 12f);
        }

        private void RebuildFullMapLandmarkUI()
        {
            if (_fullDockContainer != null)
            {
                for (int i = _fullDockContainer.childCount - 1; i >= 0; i--)
                    Destroy(_fullDockContainer.GetChild(i).gameObject);
            }

            if (_fullMapOverlayParent != null)
            {
                for (int i = _fullMapOverlayParent.childCount - 1; i >= 0; i--)
                {
                    var child = _fullMapOverlayParent.GetChild(i);
                    if (child.name.StartsWith("LandmarkBadge_"))
                        Destroy(child.gameObject);
                }
            }

            foreach (var lm in _landmarks)
            {
                if (!lm.Available) continue;
                var captured = lm;

                if (_fullDockContainer != null)
                {
                    var btnGo = new GameObject("TpBtn_" + lm.Key, typeof(RectTransform), typeof(Image), typeof(Button));
                    btnGo.transform.SetParent(_fullDockContainer, false);
                    btnGo.GetComponent<Image>().color = new Color(0.16f, 0.23f, 0.38f, 0.95f);
                    btnGo.GetComponent<Button>().onClick.AddListener(() => TeleportPlayerToLandmark(captured));

                    var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
                    txtGo.transform.SetParent(btnGo.transform, false);
                    var txtRt = txtGo.GetComponent<RectTransform>();
                    txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
                    txtRt.offsetMin = Vector2.zero; txtRt.offsetMax = Vector2.zero;
                    var txt = txtGo.GetComponent<Text>();
                    txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    txt.fontSize = 11;
                    txt.fontStyle = FontStyle.Bold;
                    txt.color = lm.Color;
                    txt.alignment = TextAnchor.MiddleCenter;
                    txt.text = lm.DockLabel;
                    txt.raycastTarget = false;
                    lm.DockBtnGo = btnGo;
                }

                if (_fullMapOverlayParent != null && lm.Key != "Spawn")
                {
                    lm.BadgeRt = CreateMapLabelBadge("LandmarkBadge_" + lm.Key, _fullMapOverlayParent, lm.BadgeLabel, lm.Color, () => TeleportPlayerToLandmark(captured));
                }
            }
        }

        private sealed class FullMapClickReceiver : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
        {
            private const float DragThresholdPx = 6f;
            private Vector2 _pressPos;
            private bool _dragged;

            public Action<PointerEventData> OnMapClick;
            public Action<PointerEventData> OnMapDrag;

            public void OnPointerDown(PointerEventData eventData)
            {
                _pressPos = eventData.position;
                _dragged = false;
            }

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left || eventData.button == PointerEventData.InputButton.Middle)
                    _dragged = true;
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left && eventData.button != PointerEventData.InputButton.Middle)
                    return;
                if (!_dragged && (eventData.position - _pressPos).sqrMagnitude >= DragThresholdPx * DragThresholdPx)
                    _dragged = true;
                if (_dragged)
                    OnMapDrag?.Invoke(eventData);
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                // Keep _dragged true until the trailing OnPointerClick (if any) is ignored
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (_dragged || eventData.dragging)
                {
                    _dragged = false;
                    return;
                }
                OnMapClick?.Invoke(eventData);
            }
        }

        private void OnFullMapDragged(PointerEventData eventData)
        {
            if (!_fullOpen || _fullImage == null || _fullMapZoom <= 1.01f) return;
            var rt = _fullImage.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 curLocal))
                return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position - eventData.delta, eventData.pressEventCamera, out Vector2 prevLocal))
                return;

            Rect rect = rt.rect;
            if (rect.width <= 1f || rect.height <= 1f) return;

            Vector2 localDelta = curLocal - prevLocal;
            Rect uv = _fullImage.uvRect;
            Vector2 deltaUV = new Vector2(
                -(localDelta.x / rect.width) * uv.width,
                -(localDelta.y / rect.height) * uv.height);
            PanFullMap(deltaUV);
            RefreshFullMarkers();
        }

        private void OnFullMapClicked(PointerEventData eventData)
        {
            if (!_fullOpen || _fullImage == null || _world == null || _player == null) return;
            if (eventData.button != PointerEventData.InputButton.Left && eventData.button != PointerEventData.InputButton.Right)
                return;

            var rt = _fullImage.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;

            Rect rect = rt.rect;
            if (rect.width <= 1f || rect.height <= 1f) return;

            float nx = Mathf.Clamp01((local.x - rect.xMin) / rect.width);
            float ny = Mathf.Clamp01((local.y - rect.yMin) / rect.height);
            Rect uv = _fullImage.uvRect;
            float u = Mathf.Clamp01(uv.x + nx * uv.width);
            float v = Mathf.Clamp01(uv.y + ny * uv.height);

            int tx = Mathf.Clamp(Mathf.RoundToInt(u * (_world.Width - 1)), 10, _world.Width - 11);
            int ty = Mathf.Clamp(Mathf.RoundToInt((1f - v) * (_world.Height - 1)), 10, _world.Height - 11);

            if (!TryFindSafeLandingSpot(_world, tx, ty, 24, 24, false, out Vector2Int safe))
                safe = FindNearestOpenAirTile(_world, tx, ty, 24);

            _player.TeleportToTile(safe.x, safe.y);
            RevealAroundPlayer();
            CloseFullMap();
        }

        private static Vector2Int FindNearestOpenAirTile(WorldMap world, int tx, int ty, int radius)
        {
            for (int r = 0; r <= radius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int cx = tx + dx;
                        int cy = ty + dy;
                        if (cx < 6 || cx >= world.Width - 6 || cy < 6 || cy >= world.Height - 6) continue;
                        if (!TileRules.IsSolid(world, cx, cy) && !TileRules.IsSolid(world, cx, cy - 1) && !TileRules.IsSolid(world, cx, cy - 2))
                            return new Vector2Int(cx, cy);
                    }
                }
            }
            return new Vector2Int(tx, ty);
        }

        private void TeleportPlayerToLandmark(MapLandmark lm)
        {
            if (lm == null || !lm.Available || _player == null || _world == null) return;
            Vector2Int safe = lm.SafeGroundTile;
            // Re-validate in case the player mined or flooded the landmark after world load
            if (!IsSafeStandingSpot(_world, safe.x, safe.y))
                TryFindSafeLandingSpot(_world, safe.x, safe.y, 40, 24, false, out safe);

            _player.TeleportToTile(safe.x, safe.y);
            RevealAroundPlayer();
            CloseFullMap();
        }

        private static void CreateFullMapActionBtn(string name, Transform parent, Vector2 anchoredPos, float width, string label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(width, 24f);
            go.GetComponent<Image>().color = new Color(0.18f, 0.28f, 0.44f, 0.95f);
            go.GetComponent<Button>().onClick.AddListener(onClick);
            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero; txtRt.offsetMax = Vector2.zero;
            var txt = txtGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 11;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.text = label;
            txt.raycastTarget = false;
        }

        private static RectTransform CreateMapLabelBadge(string name, Transform parent, string text, Color textColor, UnityEngine.Events.UnityAction onClick = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(Mathf.Max(74f, text.Length * 11f + 16f), 18f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.09f, 0.16f, 0.88f);
            bg.raycastTarget = onClick != null;
            var btn = go.GetComponent<Button>();
            if (onClick != null) btn.onClick.AddListener(onClick);
            else btn.interactable = false;

            var tGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            tGo.transform.SetParent(go.transform, false);
            var tRt = tGo.GetComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;
            var txt = tGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 11;
            txt.fontStyle = FontStyle.Bold;
            txt.color = textColor;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.text = text;
            txt.raycastTarget = false;
            return rt;
        }

    }
}
