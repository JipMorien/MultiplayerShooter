using UnityEngine;

// Sits on MuzzleFlash. Turns on a light while the flash is visible,
// so the weapon and surroundings light up briefly on a shot.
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
