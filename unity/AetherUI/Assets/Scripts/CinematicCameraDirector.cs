using UnityEngine;
using System.Collections;

/// <summary>
/// Cinematic camera director for SymbiotixEngine.
/// Provides trauma-based Perlin camera shake, subtle Qi-charge FOV push-in,
/// release Dutch tilt, and Donghua Hit-Stop (brief impact freeze frame).
/// </summary>
public class CinematicCameraDirector : MonoBehaviour
{
    public static CinematicCameraDirector Instance { get; private set; }

    private Camera mainCam;
    private Vector3 basePosition;
    private Quaternion baseRotation;
    private float baseFov = 60f;
    private bool initialized = false;

    private float trauma = 0f;
    private float targetFovOffset = 0f;
    private float currentFovOffset = 0f;
    private float targetDutch = 0f;
    private float currentDutch = 0f;
    private bool isHitStopping = false;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
    }

    private void Start()
    {
        CaptureBaseTransform();
    }

    public void CaptureBaseTransform()
    {
        mainCam = Camera.main;
        if (mainCam != null)
        {
            basePosition = mainCam.transform.position;
            baseRotation = mainCam.transform.rotation;
            baseFov = mainCam.fieldOfView;
            initialized = true;
        }
    }

    public void AddTrauma(float amount)
    {
        trauma = Mathf.Clamp01(trauma + amount);
    }

    public void SetChargingFocus(bool isCharging, float qiNormalized)
    {
        targetFovOffset = isCharging ? -Mathf.Lerp(2f, 7f, Mathf.Clamp01(qiNormalized)) : 0f;
    }

    public void TriggerReleaseKick(float intensity)
    {
        targetFovOffset = 5.5f * Mathf.Clamp(intensity * 0.5f, 0.6f, 1.6f);
        targetDutch = Random.Range(-3.2f, 3.2f);
        AddTrauma(Mathf.Clamp(intensity * 0.28f, 0.25f, 0.85f));
    }

    public void TriggerHitStop(float durationSeconds = 0.065f)
    {
        if (!isHitStopping)
        {
            StartCoroutine(HitStopRoutine(durationSeconds));
        }
    }

    private IEnumerator HitStopRoutine(float duration)
    {
        isHitStopping = true;
        float prevScale = Time.timeScale;
        Time.timeScale = 0.04f;
        yield return new WaitForSecondsRealtime(duration);
        Time.timeScale = prevScale <= 0.01f ? 1f : prevScale;
        isHitStopping = false;
    }

    private void LateUpdate()
    {
        if (!initialized)
        {
            CaptureBaseTransform();
            if (!initialized) return;
        }

        float dt = Time.unscaledDeltaTime;

        // Smooth FOV & Dutch tilt return
        targetFovOffset = Mathf.Lerp(targetFovOffset, 0f, dt * 3.5f);
        currentFovOffset = Mathf.Lerp(currentFovOffset, targetFovOffset, dt * 9f);
        mainCam.fieldOfView = baseFov + currentFovOffset;

        targetDutch = Mathf.Lerp(targetDutch, 0f, dt * 4f);
        currentDutch = Mathf.Lerp(currentDutch, targetDutch, dt * 10f);

        // Quadratic trauma Perlin shake
        Vector3 shakeOffset = Vector3.zero;
        float shakeRoll = 0f;
        if (trauma > 0.001f)
        {
            float shake = trauma * trauma;
            float t = Time.unscaledTime * 28f;
            shakeOffset = new Vector3(
                (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f * 0.45f * shake,
                (Mathf.PerlinNoise(0.2f, t) - 0.5f) * 2f * 0.45f * shake,
                0f
            );
            shakeRoll = (Mathf.PerlinNoise(t, t) - 0.5f) * 2f * 4.5f * shake;
            trauma = Mathf.Max(0f, trauma - dt * 1.65f);
        }

        mainCam.transform.position = basePosition + shakeOffset;
        mainCam.transform.rotation = baseRotation * Quaternion.Euler(0f, 0f, currentDutch + shakeRoll);
    }
}
