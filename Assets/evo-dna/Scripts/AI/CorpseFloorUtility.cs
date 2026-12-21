using System.Collections.Generic;
using UnityEngine;

namespace EvoDNA.AI
{
    /// <summary>
    /// Đo độ cao "đáy thân" THẬT của xác quái (theo đỉnh lưới đã skin), dùng để đặt xác quái nằm sát sàn.
    /// Khung bao (bounds) của SkinnedMeshRenderer luôn rộng hơn thân thật nên nếu căn theo bounds, xác sẽ bị lơ lửng.
    /// Đáy thân lấy theo nhóm vài % đỉnh thấp nhất (không lấy đúng 1 đỉnh thấp nhất) để vài đầu móng vuốt
    /// chĩa xuống không nâng cả thân quái lên khỏi sàn.
    /// </summary>
    public static class CorpseFloorUtility
    {
        public const float DefaultBodyBottomPercentile = 0.03f;

        private static Mesh bakedMesh;
        private static readonly List<Vector3> bakedVertices = new List<Vector3>(4096);
        private static float[] heightBuffer = new float[4096];

        public static bool TryGetBoundsMinY(Renderer[] renderers, Renderer exclude, out float minY)
        {
            minY = float.MaxValue;
            if (renderers == null) return false;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!IsBodyRenderer(r, exclude)) continue;
                if (r.bounds.min.y < minY) minY = r.bounds.min.y;
            }
            return minY < float.MaxValue;
        }

        public static bool TryGetBodyBottomY(Renderer[] renderers, Renderer exclude, out float bottomY)
        {
            return TryGetBodyBottomY(renderers, exclude, DefaultBodyBottomPercentile, out bottomY);
        }

        public static bool TryGetBodyBottomY(Renderer[] renderers, Renderer exclude, float percentile, out float bottomY)
        {
            bottomY = float.MaxValue;
            if (renderers == null) return false;

            int count = 0;
            float fallbackMin = float.MaxValue;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!IsBodyRenderer(r, exclude)) continue;

                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    if (bakedMesh == null)
                    {
                        bakedMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    }

                    smr.BakeMesh(bakedMesh, true);
                    bakedMesh.GetVertices(bakedVertices);
                    if (heightBuffer.Length < count + bakedVertices.Count)
                    {
                        System.Array.Resize(ref heightBuffer, Mathf.NextPowerOfTwo(count + bakedVertices.Count));
                    }

                    Matrix4x4 toWorld = smr.transform.localToWorldMatrix;
                    for (int v = 0; v < bakedVertices.Count; v++)
                    {
                        heightBuffer[count++] = toWorld.MultiplyPoint3x4(bakedVertices[v]).y;
                    }
                }
                else if (r.bounds.min.y < fallbackMin)
                {
                    fallbackMin = r.bounds.min.y;
                }
            }

            if (count > 0)
            {
                int k = Mathf.Clamp(Mathf.FloorToInt(count * Mathf.Clamp01(percentile)), 0, count - 1);
                bottomY = SelectKth(heightBuffer, count, k);
            }
            if (fallbackMin < bottomY) bottomY = fallbackMin;
            return bottomY < float.MaxValue;
        }

        /// <summary>Tìm phần tử nhỏ thứ k trong count phần tử đầu của mảng (quickselect, không cần sắp xếp toàn bộ).</summary>
        private static float SelectKth(float[] a, int count, int k)
        {
            int left = 0;
            int right = count - 1;
            while (left < right)
            {
                float pivot = a[(left + right) >> 1];
                int i = left;
                int j = right;
                while (i <= j)
                {
                    while (a[i] < pivot) i++;
                    while (a[j] > pivot) j--;
                    if (i <= j)
                    {
                        float tmp = a[i];
                        a[i] = a[j];
                        a[j] = tmp;
                        i++;
                        j--;
                    }
                }
                if (k <= j) right = j;
                else if (k >= i) left = i;
                else break;
            }
            return a[k];
        }

        private static bool IsBodyRenderer(Renderer r, Renderer exclude)
        {
            return r != null && r.enabled && r != exclude && !(r is ParticleSystemRenderer);
        }
    }
}
