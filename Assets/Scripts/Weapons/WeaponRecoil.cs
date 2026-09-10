using System.Collections;
using UnityEngine;

public class WeaponRecoil : MonoBehaviour
{
    [SerializeField] private float recoilDistance = 0.08f;
    [SerializeField] private float recoilDuration = 0.06f;

    private Vector3 originalPosition;
    private Coroutine recoilCoroutine;

    private void Awake()
    {
        originalPosition = transform.localPosition;
    }

    public void Recoil()
    {
        if (recoilCoroutine != null)
        {
            StopCoroutine(recoilCoroutine);
        }

        recoilCoroutine = StartCoroutine(RecoilAnimation());
    }

    private IEnumerator RecoilAnimation()
    {
        Vector3 recoilPosition =
            originalPosition + Vector3.back * recoilDistance;

        float elapsed = 0f;

        // Wapen naar achteren
        while (elapsed < recoilDuration)
        {
            elapsed += Time.deltaTime;

            transform.localPosition = Vector3.Lerp(
                originalPosition,
                recoilPosition,
                elapsed / recoilDuration
            );

            yield return null;
        }

        elapsed = 0f;

        // Wapen terug naar normale positie
        while (elapsed < recoilDuration)
        {
            elapsed += Time.deltaTime;

            transform.localPosition = Vector3.Lerp(
                recoilPosition,
                originalPosition,
                elapsed / recoilDuration
            );

            yield return null;
        }

        transform.localPosition = originalPosition;
        recoilCoroutine = null;
    }
}