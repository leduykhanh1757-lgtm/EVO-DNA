using System.Collections;
using UnityEngine;

namespace EvoDNA.Interaction
{
    public class GeneratorLight : MonoBehaviour
    {
        public enum LightMode
        {
            Normal,
            Flicker,
            Broken
        }

        [Header("Light Settings")]
        [SerializeField] private LightMode mode = LightMode.Normal;
        [SerializeField] private Light targetLight;
        [SerializeField] private Renderer lightFixture;

        [Header("Emission Settings")]
        [SerializeField] private Color emissionColor =
            new Color(0.898f, 0.949f, 1f);

        [SerializeField] private float emissionIntensity = 4f;

        [Header("Flicker Settings")]
        [SerializeField] private float minOnTime = 0.5f;
        [SerializeField] private float maxOnTime = 4f;

        [SerializeField] private float minOffTime = 0.05f;
        [SerializeField] private float maxOffTime = 0.4f;

        private bool hasPower;
        private Coroutine flickerRoutine;
        private Material lightMaterial;

        private void Awake()
        {
            if (targetLight == null)
                targetLight = GetComponentInChildren<Light>();

            if (lightFixture == null)
                lightFixture = GetComponentInChildren<Renderer>();

            if (lightFixture != null)
            {
                lightMaterial = lightFixture.material;
                lightMaterial.EnableKeyword("_EMISSION");
            }

            SetLightState(false);
        }

        // Nhận trạng thái cấp điện từ máy phát.
        public void SetPower(bool powered)
        {
            hasPower = powered;

            if (flickerRoutine != null)
            {
                StopCoroutine(flickerRoutine);
                flickerRoutine = null;
            }

            if (!hasPower || mode == LightMode.Broken)
            {
                SetLightState(false);
                return;
            }

            if (mode == LightMode.Normal)
            {
                SetLightState(true);
                return;
            }

            if (mode == LightMode.Flicker)
            {
                flickerRoutine = StartCoroutine(FlickerRoutine());
            }
        }

        // Điều khiển đèn nhấp nháy ngẫu nhiên.
        private IEnumerator FlickerRoutine()
        {
            while (hasPower)
            {
                SetLightState(true);

                yield return new WaitForSeconds(
                    Random.Range(minOnTime, maxOnTime));

                SetLightState(false);

                yield return new WaitForSeconds(
                    Random.Range(minOffTime, maxOffTime));
            }
        }

        // Đồng bộ nguồn sáng và vật liệu phát sáng.
        private void SetLightState(bool isOn)
        {
            if (targetLight != null)
                targetLight.enabled = isOn;

            if (lightMaterial != null)
            {
                lightMaterial.SetColor(
                    "_EmissionColor",
                    isOn
                        ? emissionColor * emissionIntensity
                        : Color.black);
            }
        }
    }
}