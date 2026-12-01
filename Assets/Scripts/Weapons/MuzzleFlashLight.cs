using UnityEngine;

// Zit op MuzzleFlash. Laat een lampje oplichten zolang de flash zichtbaar is,
// zodat het wapen en de omgeving heel even oplichten bij een schot.
[RequireComponent(typeof(ParticleSystem))]
public class MuzzleFlashLight : MonoBehaviour
{
    [SerializeField] private Light flashLight;

    private ParticleSystem flash;

    private void Awake()
    {
        flash = GetComponent<ParticleSystem>();

        if (flashLight != null)
        {
            flashLight.enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (flashLight != null)
        {
            flashLight.enabled = flash.particleCount > 0;
        }
    }
}
