using System;
using System.Collections.Generic;
using UnityEngine;

namespace TerrariaMod.World
{
    public partial class TerrariaChunkRenderer
    {
        private sealed class ChunkLayer
        {
            public readonly string LayerName;
            public readonly int SortingOrder;
            public readonly int RenderQueue;

            private GameObject _go;
            private MeshFilter _filter;
            private MeshRenderer _renderer;
            private Mesh _mesh;

            private readonly List<Vector3> _verts = new List<Vector3>(2048);
            private readonly List<Vector2> _uvs = new List<Vector2>(2048);
            private readonly List<Color32> _colors = new List<Color32>(2048);
            private readonly Dictionary<Texture2D, List<int>> _submeshTris = new Dictionary<Texture2D, List<int>>(12);
            private readonly List<Texture2D> _orderedTextures = new List<Texture2D>(12);
            private readonly List<Material> _submeshMaterials = new List<Material>(12);
            private Material[] _sharedMaterialsArray = Array.Empty<Material>();

            private struct WindQuad
            {
                public int VertBase;
                public int Tx;
                public int Ty;
                public float BaseTLx;
                public float BaseTRx;
                public float Amp;
                public bool WindBlocked;
            }
            private readonly List<WindQuad> _windQuads = new List<WindQuad>(32);

            public ChunkLayer(string layerName, int sortingOrder, int renderQueue)
            {
                LayerName = layerName;
                SortingOrder = sortingOrder;
                RenderQueue = renderQueue;
            }

            public void EnsureInitialized(Transform parent)
            {
                if (_go != null) return;
                _go = new GameObject(LayerName);
                _go.transform.SetParent(parent, false);
                _filter = _go.AddComponent<MeshFilter>();
                _renderer = _go.AddComponent<MeshRenderer>();
                _renderer.sortingOrder = SortingOrder;
                _mesh = new Mesh { name = $"Chunk_{LayerName}" };
                _mesh.MarkDynamic();
                _filter.sharedMesh = _mesh;
                _go.SetActive(false);
            }

            public void ClearBuffers()
            {
                _verts.Clear();
                _uvs.Clear();
                _colors.Clear();
                _windQuads.Clear();
                foreach (var list in _submeshTris.Values)
                    list.Clear();
                _orderedTextures.Clear();
            }

            public void RegisterLastQuadWind(int tx, int ty, float amp, bool windBlocked)
            {
                if (_verts.Count < 4) return;
                int bv = _verts.Count - 4;
                _windQuads.Add(new WindQuad
                {
                    VertBase = bv,
                    Tx = tx,
                    Ty = ty,
                    BaseTLx = _verts[bv + 1].x,
                    BaseTRx = _verts[bv + 2].x,
                    Amp = amp,
                    WindBlocked = windBlocked
                });
            }

            public void ApplyWind(WindGrid windGrid, float time)
            {
                if (_windQuads.Count == 0 || _mesh == null || _go == null || !_go.activeSelf) return;
                for (int i = 0; i < _windQuads.Count; i++)
                {
                    var wq = _windQuads[i];
                    float ambient = wq.WindBlocked ? 0f : WindGrid.GetAmbientWind(wq.Tx, wq.Ty, time) * wq.Amp;
                    float push = windGrid != null ? windGrid.GetPushOffset(wq.Tx, wq.Ty) : 0f;
                    float dx = ambient + push;

                    Vector3 tl = _verts[wq.VertBase + 1];
                    Vector3 tr = _verts[wq.VertBase + 2];
                    tl.x = wq.BaseTLx + dx;
                    tr.x = wq.BaseTRx + dx;
                    _verts[wq.VertBase + 1] = tl;
                    _verts[wq.VertBase + 2] = tr;
                }
                _mesh.SetVertices(_verts);
            }

            public void Recycle()
            {
                ClearBuffers();
                if (_mesh != null)
                    _mesh.Clear();
                if (_renderer != null)
                    _renderer.sharedMaterials = Array.Empty<Material>();
                if (_go != null)
                    _go.SetActive(false);
            }

            public void Dispose()
            {
                if (_filter != null) _filter.sharedMesh = null;
                if (_renderer != null) _renderer.sharedMaterials = Array.Empty<Material>();
                if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
                _mesh = null;
            }

            public void AddQuad(
                Texture2D tex,
                float wx, float wy, float ww, float wh, float wz,
                float px, float pyFromTop, float pw, float ph,
                Color32 col)
            {
                AddQuad(tex, wx, wy, ww, wh, wz, px, pyFromTop, pw, ph, col, col, col, col);
            }

            public void AddQuad(
                Texture2D tex,
                float wx, float wy, float ww, float wh, float wz,
                float px, float pyFromTop, float pw, float ph,
                Color32 cBL, Color32 cTL, Color32 cTR, Color32 cBR)
            {
                var tris = GetTriList(tex);
                int baseVert = _verts.Count;

                _verts.Add(new Vector3(wx, wy, wz));
                _verts.Add(new Vector3(wx, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww, wy, wz));

                const float eps = 0.15f;
                float tw = tex.width;
                float th = tex.height;
                float u0 = Mathf.Clamp01((px + eps) / tw);
                float u1 = Mathf.Clamp01((px + pw - eps) / tw);
                float vTop = Mathf.Clamp01(1f - (pyFromTop + eps) / th);
                float vBot = Mathf.Clamp01(1f - (pyFromTop + ph - eps) / th);

                _uvs.Add(new Vector2(u0, vBot));
                _uvs.Add(new Vector2(u0, vTop));
                _uvs.Add(new Vector2(u1, vTop));
                _uvs.Add(new Vector2(u1, vBot));

                _colors.Add(cBL);
                _colors.Add(cTL);
                _colors.Add(cTR);
                _colors.Add(cBR);

                tris.Add(baseVert);
                tris.Add(baseVert + 1);
                tris.Add(baseVert + 2);
                tris.Add(baseVert);
                tris.Add(baseVert + 2);
                tris.Add(baseVert + 3);
            }

            public void AddSlopeTriangle(
                Texture2D tex,
                float wx, float wy, float wz,
                float px, float pyFromTop, int slope,
                Color32 cBL, Color32 cTL, Color32 cTR, Color32 cBR)
            {
                var tris = GetTriList(tex);
                int baseVert = _verts.Count;

                const float eps = 0.15f;
                float tw = tex.width;
                float th = tex.height;
                float u0 = Mathf.Clamp01((px + eps) / tw);
                float u1 = Mathf.Clamp01((px + 16f - eps) / tw);
                float vTop = Mathf.Clamp01(1f - (pyFromTop + eps) / th);
                float vBot = Mathf.Clamp01(1f - (pyFromTop + 16f - eps) / th);

                // All triangles use clockwise winding to match AddQuad front-face culling.
                switch (slope)
                {
                    case 1: // Bottom-left solid ◣
                        _verts.Add(new Vector3(wx, wy, wz));
                        _verts.Add(new Vector3(wx, wy + 1f, wz));
                        _verts.Add(new Vector3(wx + 1f, wy, wz));
                        _uvs.Add(new Vector2(u0, vBot));
                        _uvs.Add(new Vector2(u0, vTop));
                        _uvs.Add(new Vector2(u1, vBot));
                        _colors.Add(cBL);
                        _colors.Add(cTL);
                        _colors.Add(cBR);
                        break;
                    case 2: // Bottom-right solid ◢
                        _verts.Add(new Vector3(wx, wy, wz));
                        _verts.Add(new Vector3(wx + 1f, wy + 1f, wz));
                        _verts.Add(new Vector3(wx + 1f, wy, wz));
                        _uvs.Add(new Vector2(u0, vBot));
                        _uvs.Add(new Vector2(u1, vTop));
                        _uvs.Add(new Vector2(u1, vBot));
                        _colors.Add(cBL);
                        _colors.Add(cTR);
                        _colors.Add(cBR);
                        break;
                    case 3: // Top-left solid ◤
                        _verts.Add(new Vector3(wx, wy, wz));
                        _verts.Add(new Vector3(wx, wy + 1f, wz));
                        _verts.Add(new Vector3(wx + 1f, wy + 1f, wz));
                        _uvs.Add(new Vector2(u0, vBot));
                        _uvs.Add(new Vector2(u0, vTop));
                        _uvs.Add(new Vector2(u1, vTop));
                        _colors.Add(cBL);
                        _colors.Add(cTL);
                        _colors.Add(cTR);
                        break;
                    default: // 4: Top-right solid ◥
                        _verts.Add(new Vector3(wx, wy + 1f, wz));
                        _verts.Add(new Vector3(wx + 1f, wy + 1f, wz));
                        _verts.Add(new Vector3(wx + 1f, wy, wz));
                        _uvs.Add(new Vector2(u0, vTop));
                        _uvs.Add(new Vector2(u1, vTop));
                        _uvs.Add(new Vector2(u1, vBot));
                        _colors.Add(cTL);
                        _colors.Add(cTR);
                        _colors.Add(cBR);
                        break;
                }

                tris.Add(baseVert);
                tris.Add(baseVert + 1);
                tris.Add(baseVert + 2);
            }

            public void AddSolidQuad(Texture2D tex, float wx, float wy, float ww, float wh, float wz, Color32 col)
            {
                var tris = GetTriList(tex);
                int baseVert = _verts.Count;

                _verts.Add(new Vector3(wx, wy, wz));
                _verts.Add(new Vector3(wx, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww, wy + wh, wz));
                _verts.Add(new Vector3(wx + ww, wy, wz));

                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(0f, 1f));
                _uvs.Add(new Vector2(1f, 1f));
                _uvs.Add(new Vector2(1f, 0f));

                _colors.Add(col);
                _colors.Add(col);
                _colors.Add(col);
                _colors.Add(col);

                tris.Add(baseVert);
                tris.Add(baseVert + 1);
                tris.Add(baseVert + 2);
                tris.Add(baseVert);
                tris.Add(baseVert + 2);
                tris.Add(baseVert + 3);
            }

            public bool Commit(Func<Texture2D, int, Material> getMaterial)
            {
                _mesh.Clear();
                if (_verts.Count == 0 || _orderedTextures.Count == 0)
                {
                    _renderer.sharedMaterials = Array.Empty<Material>();
                    _go.SetActive(false);
                    return false;
                }

                _mesh.SetVertices(_verts);
                _mesh.SetUVs(0, _uvs);
                _mesh.SetColors(_colors);
                _mesh.subMeshCount = _orderedTextures.Count;

                _submeshMaterials.Clear();
                for (int i = 0; i < _orderedTextures.Count; i++)
                {
                    Texture2D tex = _orderedTextures[i];
                    _mesh.SetTriangles(_submeshTris[tex], i, calculateBounds: false);
                    _submeshMaterials.Add(getMaterial(tex, RenderQueue));
                }
                _mesh.RecalculateBounds();
                _renderer.sortingOrder = SortingOrder;
                if (_sharedMaterialsArray.Length != _submeshMaterials.Count)
                    _sharedMaterialsArray = new Material[_submeshMaterials.Count];
                for (int i = 0; i < _submeshMaterials.Count; i++)
                    _sharedMaterialsArray[i] = _submeshMaterials[i];
                _renderer.sharedMaterials = _sharedMaterialsArray;
                _go.SetActive(true);
                return true;
            }

            private List<int> GetTriList(Texture2D tex)
            {
                if (!_submeshTris.TryGetValue(tex, out var tris))
                {
                    tris = new List<int>(256);
                    _submeshTris[tex] = tris;
                }
                if (tris.Count == 0)
                    _orderedTextures.Add(tex);
                return tris;
            }
        }
    }
}
