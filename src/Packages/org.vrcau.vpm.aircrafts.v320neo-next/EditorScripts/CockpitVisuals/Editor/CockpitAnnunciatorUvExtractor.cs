using System;
using System.Collections.Generic;
using UnityEngine;

namespace VAU.V320NeoNext.Editor.CockpitVisuals
{
    public static class CockpitAnnunciatorUvExtractor
    {
        private const float RectPad = 0.001f;
        private const float MinFaceTriangleUvArea = 0.0005f;
        private const float AxisTieEpsilon = 1e-5f;
        private const string FcuKnobsMaterialToken = "000_A320_V2_FCU_KNOBS";
        private const string EmissionMapProperty = "_EmissionMap";

        private struct TriInfo
        {
            public Vector2 uvA;
            public Vector2 uvB;
            public Vector2 uvC;
            public Vector2 centroid;
            public Vector4 uvRect;
            public float uvArea;
        }

        private sealed class IslandInfo
        {
            public List<int> triIndices = new List<int>();
            public Vector4 uvRect;
            public float uvArea;
            public Vector3 avgPos;
        }

        private struct QuantizedUv : IEquatable<QuantizedUv>
        {
            public readonly int u;
            public readonly int v;

            public QuantizedUv(Vector2 uv)
            {
                u = Mathf.RoundToInt(uv.x * 100000f);
                v = Mathf.RoundToInt(uv.y * 100000f);
            }

            public bool Equals(QuantizedUv other)
            {
                return u == other.u && v == other.v;
            }

            public override bool Equals(object obj)
            {
                return obj is QuantizedUv other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (u * 397) ^ v;
                }
            }
        }

        public static bool TryExtract(
            MeshRenderer renderer,
            int materialIndex,
            out Vector4 chan0Rect,
            out Vector4 chan1Rect,
            out float suggestedBacklightScale)
        {
            chan0Rect = Vector4.zero;
            chan1Rect = Vector4.zero;
            suggestedBacklightScale = 0f;

            if (renderer == null) return false;
            MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null) return false;

            Mesh mesh = meshFilter.sharedMesh;
            if (materialIndex < 0 || materialIndex >= mesh.subMeshCount) return false;

            int[] triangles = mesh.GetTriangles(materialIndex);
            Vector2[] uvs = mesh.uv;
            Vector3[] vertices = mesh.vertices;
            if (triangles == null || triangles.Length < 3 || uvs == null || uvs.Length == 0 || vertices == null || vertices.Length == 0)
            {
                return false;
            }

            int triCount = triangles.Length / 3;
            TriInfo[] tris = new TriInfo[triCount];
            int[] parent = new int[vertices.Length];
            for (int i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
            }

            for (int t = 0; t < triCount; t++)
            {
                int i0 = triangles[t * 3];
                int i1 = triangles[t * 3 + 1];
                int i2 = triangles[t * 3 + 2];
                Union(parent, i0, i1);
                Union(parent, i1, i2);

                Vector2 uv0 = uvs[i0];
                Vector2 uv1 = uvs[i1];
                Vector2 uv2 = uvs[i2];

                float minU = Mathf.Min(uv0.x, Mathf.Min(uv1.x, uv2.x));
                float minV = Mathf.Min(uv0.y, Mathf.Min(uv1.y, uv2.y));
                float maxU = Mathf.Max(uv0.x, Mathf.Max(uv1.x, uv2.x));
                float maxV = Mathf.Max(uv0.y, Mathf.Max(uv1.y, uv2.y));
                float area = 0.5f * Mathf.Abs((uv1.x - uv0.x) * (uv2.y - uv0.y) - (uv2.x - uv0.x) * (uv1.y - uv0.y));

                tris[t] = new TriInfo
                {
                    uvA = uv0,
                    uvB = uv1,
                    uvC = uv2,
                    centroid = (uv0 + uv1 + uv2) / 3f,
                    uvRect = new Vector4(minU, minV, maxU, maxV),
                    uvArea = area
                };
            }

            Dictionary<int, IslandInfo> islandMap = new Dictionary<int, IslandInfo>();
            for (int t = 0; t < triCount; t++)
            {
                int i0 = triangles[t * 3];
                int i1 = triangles[t * 3 + 1];
                int i2 = triangles[t * 3 + 2];
                int root = Find(parent, i0);

                if (!islandMap.TryGetValue(root, out IslandInfo island))
                {
                    island = new IslandInfo
                    {
                        uvRect = tris[t].uvRect,
                        uvArea = 0f,
                        avgPos = Vector3.zero
                    };
                    islandMap[root] = island;
                }
                else
                {
                    island.uvRect = UnionRect(island.uvRect, tris[t].uvRect);
                }

                island.triIndices.Add(t);
                island.uvArea += tris[t].uvArea;
                island.avgPos += (vertices[i0] + vertices[i1] + vertices[i2]) / 3f;
            }

            List<IslandInfo> islands = new List<IslandInfo>(islandMap.Count);
            foreach (KeyValuePair<int, IslandInfo> kvp in islandMap)
            {
                IslandInfo island = kvp.Value;
                if (island.triIndices.Count > 0)
                {
                    island.avgPos /= island.triIndices.Count;
                }
                islands.Add(island);
            }

            if (islands.Count == 0) return false;

            Material[] sharedMaterials = renderer.sharedMaterials;
            Material mat = sharedMaterials != null && materialIndex < sharedMaterials.Length ? sharedMaterials[materialIndex] : null;
            bool isFcuMaterial = mat != null && mat.name.IndexOf(FcuKnobsMaterialToken, StringComparison.OrdinalIgnoreCase) >= 0;
            Texture emissionTex = mat != null && mat.HasProperty(EmissionMapProperty) ? mat.GetTexture(EmissionMapProperty) : null;
            bool hasEmissionMap = emissionTex != null;

            if (islands.Count == 2 && !isFcuMaterial)
            {
                IslandInfo first = islands[0];
                IslandInfo second = islands[1];
                float dy = first.avgPos.y - second.avgPos.y;
                bool firstIsUpper;
                if (Mathf.Abs(dy) >= AxisTieEpsilon)
                {
                    firstIsUpper = dy > 0f;
                }
                else
                {
                    firstIsUpper = first.avgPos.z >= second.avgPos.z;
                }

                IslandInfo upper = firstIsUpper ? first : second;
                IslandInfo lower = firstIsUpper ? second : first;
                chan0Rect = PadRect(upper.uvRect);
                chan1Rect = PadRect(lower.uvRect);
                suggestedBacklightScale = 0f;
                return true;
            }

            if (islands.Count == 1 && !isFcuMaterial && (!hasEmissionMap || islands[0].triIndices.Count < 4))
            {
                chan0Rect = PadRect(islands[0].uvRect);
                chan1Rect = Vector4.zero;
                suggestedBacklightScale = 0f;
                return true;
            }

            List<int> faceTris = SelectMainFaceTriangles(islands, tris);
            if (faceTris.Count == 0)
            {
                IslandInfo largest = FindLargestIsland(islands);
                chan0Rect = PadRect(largest.uvRect);
                chan1Rect = Vector4.zero;
                suggestedBacklightScale = 0f;
                return true;
            }

            Vector4 fullFaceRect = UnionRects(tris, faceTris);
            if ((isFcuMaterial || hasEmissionMap) && emissionTex != null && TrySplitIntoTwoHalves(tris, faceTris, out List<int> halfA, out List<int> halfB))
            {
                Vector4 rectA = UnionRects(tris, halfA);
                Vector4 rectB = UnionRects(tris, halfB);

                if (HasPositiveSize(rectA) && HasPositiveSize(rectB) &&
                    TryEvaluateEmissionSplit(emissionTex, rectA, rectB, out bool aIsGreenIndicator, out bool bIsGreenIndicator))
                {
                    if (aIsGreenIndicator)
                    {
                        chan0Rect = PadRect(rectA);
                        chan1Rect = Vector4.zero;
                        suggestedBacklightScale = 1f;
                        return true;
                    }

                    if (bIsGreenIndicator)
                    {
                        chan0Rect = PadRect(rectB);
                        chan1Rect = Vector4.zero;
                        suggestedBacklightScale = 1f;
                        return true;
                    }
                }
            }

            if (isFcuMaterial && emissionTex != null && TryExtractFcuGreenLedRect(emissionTex, fullFaceRect, out Vector4 greenLedRect))
            {
                chan0Rect = greenLedRect;
                chan1Rect = Vector4.zero;
                suggestedBacklightScale = 1f;
                return true;
            }

            chan0Rect = PadRect(fullFaceRect);
            chan1Rect = Vector4.zero;
            suggestedBacklightScale = 0f;
            return true;
        }

        private static List<int> SelectMainFaceTriangles(List<IslandInfo> islands, TriInfo[] tris)
        {
            IslandInfo bestIsland = null;
            float bestArea = -1f;

            for (int i = 0; i < islands.Count; i++)
            {
                IslandInfo island = islands[i];
                int count = island.triIndices.Count;
                if (count >= 2 && count <= 6 && island.uvArea > bestArea)
                {
                    bestArea = island.uvArea;
                    bestIsland = island;
                }
            }

            if (bestIsland != null)
            {
                return new List<int>(bestIsland.triIndices);
            }

            List<int> largeTris = new List<int>();
            for (int i = 0; i < tris.Length; i++)
            {
                if (tris[i].uvArea > MinFaceTriangleUvArea)
                {
                    largeTris.Add(i);
                }
            }

            if (largeTris.Count > 0)
            {
                return largeTris;
            }

            IslandInfo largest = FindLargestIsland(islands);
            return new List<int>(largest.triIndices);
        }

        private static IslandInfo FindLargestIsland(List<IslandInfo> islands)
        {
            IslandInfo best = islands[0];
            for (int i = 1; i < islands.Count; i++)
            {
                if (islands[i].uvArea > best.uvArea)
                {
                    best = islands[i];
                }
            }
            return best;
        }

        private static bool TrySplitIntoTwoHalves(TriInfo[] tris, List<int> faceTris, out List<int> halfA, out List<int> halfB)
        {
            halfA = new List<int>();
            halfB = new List<int>();
            int n = faceTris.Count;
            if (n < 2) return false;

            int[] parent = new int[n];
            for (int i = 0; i < n; i++)
            {
                parent[i] = i;
            }

            for (int i = 0; i < n; i++)
            {
                TriInfo a = tris[faceTris[i]];
                for (int j = i + 1; j < n; j++)
                {
                    TriInfo b = tris[faceTris[j]];
                    if (ShareUvEdge(a, b))
                    {
                        Union(parent, i, j);
                    }
                }
            }

            Dictionary<int, List<int>> components = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                int root = Find(parent, i);
                if (!components.TryGetValue(root, out List<int> list))
                {
                    list = new List<int>();
                    components[root] = list;
                }
                list.Add(faceTris[i]);
            }

            if (components.Count == 2)
            {
                int idx = 0;
                foreach (KeyValuePair<int, List<int>> kvp in components)
                {
                    if (idx == 0) halfA = kvp.Value;
                    else halfB = kvp.Value;
                    idx++;
                }
                return halfA.Count > 0 && halfB.Count > 0;
            }

            float meanU = 0f;
            float meanV = 0f;
            float[] us = new float[n];
            float[] vs = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 c = tris[faceTris[i]].centroid;
                us[i] = c.x;
                vs[i] = c.y;
                meanU += c.x;
                meanV += c.y;
            }
            meanU /= n;
            meanV /= n;

            float varU = 0f;
            float varV = 0f;
            for (int i = 0; i < n; i++)
            {
                float du = us[i] - meanU;
                float dv = vs[i] - meanV;
                varU += du * du;
                varV += dv * dv;
            }

            Array.Sort(us);
            Array.Sort(vs);
            float maxGapU = 0f;
            float gapMidU = meanU;
            float maxGapV = 0f;
            float gapMidV = meanV;
            for (int i = 1; i < n; i++)
            {
                float gu = us[i] - us[i - 1];
                if (gu > maxGapU)
                {
                    maxGapU = gu;
                    gapMidU = 0.5f * (us[i] + us[i - 1]);
                }

                float gv = vs[i] - vs[i - 1];
                if (gv > maxGapV)
                {
                    maxGapV = gv;
                    gapMidV = 0.5f * (vs[i] + vs[i - 1]);
                }
            }

            bool useU;
            float splitValue;
            if (Mathf.Abs(maxGapU - maxGapV) > AxisTieEpsilon)
            {
                useU = maxGapU > maxGapV;
                splitValue = useU ? gapMidU : gapMidV;
            }
            else
            {
                useU = varU >= varV;
                splitValue = useU ? meanU : meanV;
            }

            for (int i = 0; i < n; i++)
            {
                int triIdx = faceTris[i];
                float val = useU ? tris[triIdx].centroid.x : tris[triIdx].centroid.y;
                if (val < splitValue)
                {
                    halfA.Add(triIdx);
                }
                else
                {
                    halfB.Add(triIdx);
                }
            }

            return halfA.Count > 0 && halfB.Count > 0;
        }

        private static bool ShareUvEdge(TriInfo a, TriInfo b)
        {
            QuantizedUv a0 = new QuantizedUv(a.uvA);
            QuantizedUv a1 = new QuantizedUv(a.uvB);
            QuantizedUv a2 = new QuantizedUv(a.uvC);

            QuantizedUv b0 = new QuantizedUv(b.uvA);
            QuantizedUv b1 = new QuantizedUv(b.uvB);
            QuantizedUv b2 = new QuantizedUv(b.uvC);

            int shared = 0;
            if (a0.Equals(b0) || a0.Equals(b1) || a0.Equals(b2)) shared++;
            if (a1.Equals(b0) || a1.Equals(b1) || a1.Equals(b2)) shared++;
            if (a2.Equals(b0) || a2.Equals(b1) || a2.Equals(b2)) shared++;
            return shared >= 2;
        }

        private static bool TryExtractFcuGreenLedRect(Texture emissionTex, Vector4 faceRect, out Vector4 greenLedRect)
        {
            greenLedRect = Vector4.zero;
            int width = 1024;
            int height = 1024;

            RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Texture2D readable = null;

            try
            {
                Graphics.Blit(emissionTex, rt);
                RenderTexture.active = rt;
                readable = new Texture2D(width, height, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readable.Apply();

                Color[] pixels = readable.GetPixels();
                int x0 = Mathf.Clamp(Mathf.FloorToInt(faceRect.x * width), 0, width - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(faceRect.z * width), 0, width - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(faceRect.y * height), 0, height - 1);
                int y1 = Mathf.Clamp(Mathf.CeilToInt(faceRect.w * height), 0, height - 1);

                float gMinU = 1f;
                float gMinV = 1f;
                float gMaxU = 0f;
                float gMaxV = 0f;
                int gCount = 0;

                float aMinU = 1f;
                float aMinV = 1f;
                float aMaxU = 0f;
                float aMaxV = 0f;
                int aCount = 0;

                for (int y = y0; y <= y1; y++)
                {
                    int rowOffset = y * width;
                    float fv = (y + 0.5f) / height;
                    for (int x = x0; x <= x1; x++)
                    {
                        Color c = pixels[rowOffset + x];
                        if (c.g > 0.15f && c.g > c.r * 1.25f)
                        {
                            float fu = (x + 0.5f) / width;
                            if (fu < gMinU) gMinU = fu;
                            if (fv < gMinV) gMinV = fv;
                            if (fu > gMaxU) gMaxU = fu;
                            if (fv > gMaxV) gMaxV = fv;
                            gCount++;
                        }
                        else if (c.r > 0.15f && c.r > c.g * 1.15f)
                        {
                            float fu = (x + 0.5f) / width;
                            if (fu < aMinU) aMinU = fu;
                            if (fv < aMinV) aMinV = fv;
                            if (fu > aMaxU) aMaxU = fu;
                            if (fv > aMaxV) aMaxV = fv;
                            aCount++;
                        }
                    }
                }

                if (gCount < 20 || aCount < 20)
                {
                    return false;
                }

                bool disjointV = gMaxV < aMinV || aMaxV < gMinV;
                bool disjointU = gMaxU < aMinU || aMaxU < gMinU;
                if (!disjointV && !disjointU)
                {
                    return false;
                }

                const float pad = 0.002f;
                float outMinU = Mathf.Clamp01(gMinU - pad);
                float outMinV = Mathf.Clamp01(gMinV - pad);
                float outMaxU = Mathf.Clamp01(gMaxU + pad);
                float outMaxV = Mathf.Clamp01(gMaxV + pad);

                if (disjointU)
                {
                    if (gMaxU < aMinU)
                    {
                        float mid = 0.5f * (gMaxU + aMinU);
                        outMaxU = Mathf.Min(outMaxU, mid - 0.0001f);
                    }
                    else
                    {
                        float mid = 0.5f * (aMaxU + gMinU);
                        outMinU = Mathf.Max(outMinU, mid + 0.0001f);
                    }
                }

                if (disjointV)
                {
                    if (gMaxV < aMinV)
                    {
                        float mid = 0.5f * (gMaxV + aMinV);
                        outMaxV = Mathf.Min(outMaxV, mid - 0.0001f);
                    }
                    else
                    {
                        float mid = 0.5f * (aMaxV + gMinV);
                        outMinV = Mathf.Max(outMinV, mid + 0.0001f);
                    }
                }

                if (outMaxU <= outMinU || outMaxV <= outMinV)
                {
                    return false;
                }

                greenLedRect = new Vector4(outMinU, outMinV, outMaxU, outMaxV);
                return true;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                if (readable != null)
                {
                    UnityEngine.Object.DestroyImmediate(readable);
                }
            }
        }

        private static bool TryEvaluateEmissionSplit(
            Texture emissionTex,
            Vector4 rectA,
            Vector4 rectB,
            out bool aIsGreenIndicator,
            out bool bIsGreenIndicator)
        {
            aIsGreenIndicator = false;
            bIsGreenIndicator = false;

            int width = Mathf.Clamp(emissionTex.width, 1, 2048);
            int height = Mathf.Clamp(emissionTex.height, 1, 2048);

            RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Texture2D readable = null;

            try
            {
                Graphics.Blit(emissionTex, rt);
                RenderTexture.active = rt;
                readable = new Texture2D(width, height, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readable.Apply();

                Color[] pixels = readable.GetPixels();
                MeasureColorDominance(pixels, width, height, rectA, out int greenA, out int amberA);
                MeasureColorDominance(pixels, width, height, rectB, out int greenB, out int amberB);

                bool aGreen = greenA > amberA && greenA > 0;
                bool aAmber = amberA > greenA && amberA > 0;
                bool bGreen = greenB > amberB && greenB > 0;
                bool bAmber = amberB > greenB && amberB > 0;

                if (aGreen && bAmber)
                {
                    aIsGreenIndicator = true;
                    return true;
                }

                if (bGreen && aAmber)
                {
                    bIsGreenIndicator = true;
                    return true;
                }

                return false;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                if (readable != null)
                {
                    UnityEngine.Object.DestroyImmediate(readable);
                }
            }
        }

        private static void MeasureColorDominance(
            Color[] pixels,
            int width,
            int height,
            Vector4 rect,
            out int greenCount,
            out int amberRedCount)
        {
            greenCount = 0;
            amberRedCount = 0;

            int x0 = Mathf.Clamp(Mathf.FloorToInt(rect.x * width), 0, width - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(rect.z * width), 0, width - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(rect.y * height), 0, height - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(rect.w * height), 0, height - 1);

            for (int y = y0; y <= y1; y++)
            {
                int rowOffset = y * width;
                for (int x = x0; x <= x1; x++)
                {
                    Color p = pixels[rowOffset + x];
                    if (p.g > p.r * 1.2f && p.g > 0.15f)
                    {
                        greenCount++;
                    }
                    else if (p.r > p.g && p.r > 0.15f)
                    {
                        amberRedCount++;
                    }
                }
            }
        }

        private static Vector4 UnionRects(TriInfo[] tris, List<int> triIndices)
        {
            Vector4 rect = tris[triIndices[0]].uvRect;
            for (int i = 1; i < triIndices.Count; i++)
            {
                rect = UnionRect(rect, tris[triIndices[i]].uvRect);
            }
            return rect;
        }

        private static Vector4 UnionRect(Vector4 a, Vector4 b)
        {
            return new Vector4(
                Mathf.Min(a.x, b.x),
                Mathf.Min(a.y, b.y),
                Mathf.Max(a.z, b.z),
                Mathf.Max(a.w, b.w));
        }

        private static Vector4 PadRect(Vector4 r)
        {
            return new Vector4(
                Mathf.Clamp01(r.x - RectPad),
                Mathf.Clamp01(r.y - RectPad),
                Mathf.Clamp01(r.z + RectPad),
                Mathf.Clamp01(r.w + RectPad));
        }

        private static bool HasPositiveSize(Vector4 r)
        {
            return r.z > r.x && r.w > r.y;
        }

        private static int Find(int[] parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a);
            int rb = Find(parent, b);
            if (ra != rb)
            {
                parent[rb] = ra;
            }
        }
    }
}
