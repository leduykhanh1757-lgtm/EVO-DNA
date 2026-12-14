
using UnityEngine;
using EvoDNA.Audio;

namespace EvoDNA.Interaction
{
    [DisallowMultipleComponent]
    public class ChemicalBreak : MonoBehaviour
    {
        [Header("Break Effects")]
        [SerializeField] private GameObject brokenPrefab;
        [SerializeField] private GameObject splashEffect;
        [SerializeField] private AudioClip breakSound;

        [Header("Settings")]
        [SerializeField] private float debrisLifetime = 5f;
        [SerializeField] private float explosionForce = 2f;
        [SerializeField] private float explosionRadius = 0.5f;

        private bool isBroken;

        public void ResetForCheckpoint()
        {
            isBroken = false;
        }

        public void Break(Vector3 impactPoint)
        {
            if (isBroken) return;

            isBroken = true;

            if (brokenPrefab != null)
            {
                GameObject debris = Instantiate(brokenPrefab, impactPoint, transform.rotation);

                Rigidbody[] fragments = debris.GetComponentsInChildren<Rigidbody>();

                foreach (Rigidbody fragment in fragments)
                {
                    fragment.AddExplosionForce(explosionForce, impactPoint, explosionRadius, 0.2f, ForceMode.Impulse);
                }

                Destroy(debris, debrisLifetime);
            }

            if (splashEffect != null)
            {
                GameObject effect = Instantiate(splashEffect, impactPoint, Quaternion.identity);

                Destroy(effect, debrisLifetime);
            }

            if (breakSound != null)
            {
                AudioSource.PlayClipAtPoint(breakSound, impactPoint);
            }
            else
            {
                AudioManager.Instance.PlayChemicalBreak(impactPoint);
            }

            gameObject.SetActive(false);
        }
    }
}
