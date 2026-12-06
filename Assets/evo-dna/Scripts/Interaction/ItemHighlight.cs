
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EvoDNA.Interaction
{
    [DisallowMultipleComponent]
    public class ItemHighlight : MonoBehaviour
    {
        [Header("Outline Material")]
        [SerializeField] private Material outlineMaterial;

        [Header("Normal State")]
        [SerializeField] private Color normalColor =
            new Color32(229, 237, 242, 255);

        [Range(0f, 1f)]
        [SerializeField] private float normalIntensity = 0.25f;

        [Header("Focused State")]
        [SerializeField] private Color focusedColor =
            new Color32(232, 212, 154, 255);

        [Range(0f, 1f)]
        [SerializeField] private float focusedIntensity = 0.6f;

        [Header("Outline Settings")]
        [Range(0f, 5f)]
        [SerializeField] private float outlineWidth = 1.5f;

        [SerializeField] private float transitionDuration = 0.15f;

        // NEW: Item Highlight
        [Header("Outline HDR Settings")]
        [Range(1f, 5f)]
        [SerializeField] private float normalHDRIntensity = 1f;

        [Range(1f, 5f)]
        [SerializeField] private float focusedHDRIntensity = 2.5f;

        // NEW: Item Highlight
        [Header("Surface Emission Settings")]
        [SerializeField] private bool enableSurfaceEmission = true;

        [Range(0f, 2f)]
        [SerializeField] private float normalEmissionIntensity = 0.15f;

        [Range(0f, 2f)]
        [SerializeField] private float focusedEmissionIntensity = 0.45f;

        private readonly Dictionary<Material, Color> originalEmissionColors =
            new Dictionary<Material, Color>();

        private readonly List<Material> surfaceMaterials =
            new List<Material>();

        private readonly List<MeshRenderer> outlineRenderers =
            new List<MeshRenderer>();

        private Material runtimeMaterial;

        private bool isFocused;
        private bool isHidden;

        private float focusAmount;

        private DraggableProp draggableProp;

        public bool IsFocused => isFocused;

        private void Awake()
        {
            draggableProp = GetComponent<DraggableProp>();

            if (outlineMaterial == null)
            {
                Debug.LogWarning(
                    "[ItemHighlight] Chưa gán Outline Material!",
                    this);

                enabled = false;
                return;
            }

            // Tạo material riêng cho từng vật phẩm
            runtimeMaterial = new Material(outlineMaterial);

            CreateOutlineMeshes();

            // NEW: Item Highlight
            InitializeSurfaceEmission();

            UpdateOutlineMaterial();
        }

        private void OnEnable()
        {
            isFocused = false;
            isHidden = false;
            focusAmount = 0f;

            SetOutlineVisible(true);
            UpdateOutlineMaterial();
        }

        private void Update()
        {
            // Không phát sáng khi đang cầm vật phẩm
            bool isCarried = draggableProp != null &&
                             draggableProp.IsCarried;

            bool shouldShow = !isHidden && !isCarried;

            SetOutlineVisible(shouldShow);

            if (!shouldShow)
            {
                isFocused = false;
                focusAmount = 0f;
                return;
            }

            // Chuyển đổi mượt giữa trắng và vàng
            float target = isFocused ? 1f : 0f;

            float speed = 1f /
                Mathf.Max(transitionDuration, 0.01f);

            focusAmount = Mathf.MoveTowards(
                focusAmount,
                target,
                Time.deltaTime * speed);

            UpdateOutlineMaterial();
        }

        private void CreateOutlineMeshes()
        {
            MeshFilter[] meshFilters =
                GetComponentsInChildren<MeshFilter>(true);

            foreach (MeshFilter source in meshFilters)
            {
                if (source.sharedMesh == null)
                    continue;

                MeshRenderer sourceRenderer =
                    source.GetComponent<MeshRenderer>();

                if (sourceRenderer == null)
                    continue;

                // Tạo lớp mesh riêng cho hiệu ứng viền
                GameObject outlineObject =
                    new GameObject("Item_Outline");

                outlineObject.layer = source.gameObject.layer;

                outlineObject.transform.SetParent(
                    source.transform, false);

                outlineObject.transform.localPosition =
                    Vector3.zero;

                outlineObject.transform.localRotation =
                    Quaternion.identity;

                outlineObject.transform.localScale =
                    Vector3.one;

                MeshFilter outlineFilter =
                    outlineObject.AddComponent<MeshFilter>();

                outlineFilter.sharedMesh = source.sharedMesh;

                MeshRenderer outlineRenderer =
                    outlineObject.AddComponent<MeshRenderer>();

                // Hỗ trợ vật phẩm có nhiều material
                int subMeshCount =
                    source.sharedMesh.subMeshCount;

                Material[] materials =
                    new Material[subMeshCount];

                for (int i = 0; i < subMeshCount; i++)
                {
                    materials[i] = runtimeMaterial;
                }

                outlineRenderer.sharedMaterials = materials;

                // Outline không tạo hoặc nhận bóng đổ
                outlineRenderer.shadowCastingMode =
                    ShadowCastingMode.Off;

                outlineRenderer.receiveShadows = false;

                outlineRenderer.lightProbeUsage =
                    LightProbeUsage.Off;

                outlineRenderer.reflectionProbeUsage =
                    ReflectionProbeUsage.Off;

                outlineRenderers.Add(outlineRenderer);
            }
        }

        // NEW: Item Highlight
        private void InitializeSurfaceEmission()
        {
            MeshRenderer[] renderers =
                GetComponentsInChildren<MeshRenderer>(true);

            foreach (MeshRenderer sourceRenderer in renderers)
            {
                if (outlineRenderers.Contains(sourceRenderer))
                    continue;

                Material[] sharedMaterials =
                    sourceRenderer.sharedMaterials;

                for (int i = 0; i < sharedMaterials.Length; i++)
                {
                    Material sourceMaterial = sharedMaterials[i];

                    if (sourceMaterial == null ||
                        !sourceMaterial.HasProperty("_EmissionColor"))
                        continue;

                    Material surfaceMaterial =
                        new Material(sourceMaterial);

                    originalEmissionColors[surfaceMaterial] =
                        surfaceMaterial.GetColor("_EmissionColor");

                    surfaceMaterial.EnableKeyword("_EMISSION");

                    sharedMaterials[i] = surfaceMaterial;

                    surfaceMaterials.Add(surfaceMaterial);
                }

                sourceRenderer.sharedMaterials = sharedMaterials;
            }
        }

        // NEW: Item Highlight
        private void UpdateSurfaceEmission(bool visible)
        {
            Color emissionColor = Color.Lerp(
                normalColor,
                focusedColor,
                focusAmount);

            float emissionIntensity = Mathf.Lerp(
                normalEmissionIntensity,
                focusedEmissionIntensity,
                focusAmount);

            foreach (Material surfaceMaterial in surfaceMaterials)
            {
                if (surfaceMaterial == null)
                    continue;

                Color originalColor =
                    originalEmissionColors[surfaceMaterial];

                Color finalColor =
                    visible && enableSurfaceEmission
                        ? originalColor +
                          emissionColor * emissionIntensity
                        : originalColor;

                surfaceMaterial.SetColor(
                    "_EmissionColor",
                    finalColor);
            }
        }

        private void UpdateOutlineMaterial()
        {
            if (runtimeMaterial == null)
                return;

            Color currentColor = Color.Lerp(
                normalColor,
                focusedColor,
                focusAmount);

            float currentIntensity = Mathf.Lerp(
                normalIntensity,
                focusedIntensity,
                focusAmount);

            runtimeMaterial.SetColor(
                "_OutlineColor",
                currentColor);

            runtimeMaterial.SetFloat(
                "_OutlineWidth",
                outlineWidth);

            runtimeMaterial.SetFloat(
                "_OutlineIntensity",
                currentIntensity);

            // NEW: Item Highlight
            float currentHDRIntensity = Mathf.Lerp(
                normalHDRIntensity,
                focusedHDRIntensity,
                focusAmount);

            runtimeMaterial.SetFloat(
                "_OutlineHDRIntensity",
                currentHDRIntensity);

            // NEW: Item Highlight
            UpdateSurfaceEmission(true);
        }

        public void SetFocused(bool focused)
        {
            isFocused = focused;
        }

        public void SetHighlightVisible(bool visible)
        {
            isHidden = !visible;

            if (!visible)
            {
                isFocused = false;
                focusAmount = 0f;
            }

            SetOutlineVisible(visible);
        }

        private void SetOutlineVisible(bool visible)
        {
            // NEW: Item Highlight
            UpdateSurfaceEmission(visible);

            foreach (MeshRenderer outline in outlineRenderers)
            {
                if (outline != null &&
                    outline.enabled != visible)
                {
                    outline.enabled = visible;
                }
            }
        }

        private void OnDisable()
        {
            isFocused = false;
            focusAmount = 0f;

            SetOutlineVisible(false);
        }

        private void OnDestroy()
        {
            // NEW: Item Highlight
            foreach (Material surfaceMaterial in surfaceMaterials)
            {
                if (surfaceMaterial != null)
                {
                    Destroy(surfaceMaterial);
                }
            }

            surfaceMaterials.Clear();
            originalEmissionColors.Clear();

            foreach (MeshRenderer outline in outlineRenderers)
            {
                if (outline != null)
                {
                    Destroy(outline.gameObject);
                }
            }

            if (runtimeMaterial != null)
            {
                Destroy(runtimeMaterial);
            }
        }
    }
}
