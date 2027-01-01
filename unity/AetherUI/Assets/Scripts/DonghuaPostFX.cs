using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections;

/// <summary>
/// Runtime URP Volume post-processing director for Donghua cinema feel.
/// Drives HDR Bloom, Chromatic Aberration spikes, Lens Distortion shockwaves,
/// Anticipation desaturation (Xuli), and 2-frame Impact Flashes (Dajigan).
/// Built strictly on URP native overrides for 60 FPS Intel Iris Xe performance.
/// </summary>
public class DonghuaPostFX : MonoBehaviour
{
    public static DonghuaPostFX Instance { get; private set; }

    private Volume globalVolume;
    private VolumeProfile profile;

    private Bloom bloom;
    private ChromaticAberration chromatic;
    private LensDistortion lens;
    private ColorAdjustments colorAdj;
    private Vignette vignette;

    private Coroutine activePulse;

    private const float BaseBloomIntensity = 0.85f;
    private const float BaseVignetteIntensity = 0.22f;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        SetupRuntimeVolume();
    }

    private void SetupRuntimeVolume()
    {
        // Enable post-processing on Main Camera (URP)
        Camera cam = Camera.main;
        if (cam != null)
        {
            var camData = cam.GetUniversalAdditionalCameraData();
            if (camData != null)
            {
                camData.renderPostProcessing = true;
            }
        }

        GameObject volObj = new GameObject("DonghuaGlobalVolume");
        volObj.transform.SetParent(transform, false);
        globalVolume = volObj.AddComponent<Volume>();
        globalVolume.isGlobal = true;
        globalVolume.priority = 100f;

        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        globalVolume.profile = profile;

        bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.85f);
        bloom.intensity.Override(BaseBloomIntensity);
        bloom.scatter.Override(0.68f);
        bloom.tint.Override(Color.white);

        chromatic = profile.Add<ChromaticAberration>(true);
        chromatic.intensity.Override(0f);

        lens = profile.Add<LensDistortion>(true);
        lens.intensity.Override(0f);
        lens.scale.Override(1f);

        colorAdj = profile.Add<ColorAdjustments>(true);
        colorAdj.postExposure.Override(0f);
        colorAdj.saturation.Override(8f);
        colorAdj.contrast.Override(10f);

        vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(BaseVignetteIntensity);
        vignette.smoothness.Override(0.4f);
        vignette.color.Override(new Color(0.02f, 0.02f, 0.08f, 1f));
    }

    /// <summary>
    /// Donghua Anticipation (Xuli): briefly suppresses saturation and tightens vignette
    /// right before a high-power technique unleashes.
    /// </summary>
    public void TriggerAnticipation(float duration, Color elementColor)
    {
        if (activePulse != null) StopCoroutine(activePulse);
        activePulse = StartCoroutine(AnticipationRoutine(duration, elementColor));
    }

    private IEnumerator AnticipationRoutine(float duration, Color elementColor)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(elapsed / duration);
            colorAdj.saturation.Override(Mathf.Lerp(8f, -42f, p));
            vignette.intensity.Override(Mathf.Lerp(BaseVignetteIntensity, 0.44f, p));
            lens.intensity.Override(Mathf.Lerp(0f, 0.14f, p));
            bloom.tint.Override(Color.Lerp(Color.white, elementColor, p * 0.5f));
            yield return null;
        }
    }

    /// <summary>
    /// Donghua Impact Frame (Dajigan): 2-frame high-contrast flash + radial chromatic aberration
    /// + outward lens shockwave + elemental HDR bloom burst.
    /// </summary>
    public void TriggerImpactFrame(Color elementColor, float intensity)
    {
        if (activePulse != null) StopCoroutine(activePulse);
        activePulse = StartCoroutine(ImpactRoutine(elementColor, Mathf.Clamp(intensity, 0.8f, 3.5f)));
    }

    private IEnumerator ImpactRoutine(Color elementColor, float power)
    {
        // Frame 1-2: crisp high-contrast Donghua impact flash
        colorAdj.postExposure.Override(1.35f * Mathf.Clamp01(power * 0.5f));
        colorAdj.contrast.Override(55f);
        colorAdj.saturation.Override(-65f);
        bloom.intensity.Override(BaseBloomIntensity + 1.8f * power);
        bloom.tint.Override(Color.Lerp(Color.white, elementColor, 0.65f));
        chromatic.intensity.Override(Mathf.Clamp01(0.45f * power));
        lens.intensity.Override(-0.32f * Mathf.Clamp01(power * 0.6f));
        vignette.intensity.Override(0.42f);

        yield return new WaitForSecondsRealtime(0.045f);

        // Smooth decay back to baseline
        float decayDur = 0.35f;
        float elapsed = 0f;
        float startBloom = bloom.intensity.value;
        float startCA = chromatic.intensity.value;
        float startLens = lens.intensity.value;

        while (elapsed < decayDur)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / decayDur);
            float ease = 1f - (1f - t) * (1f - t);

            colorAdj.postExposure.Override(Mathf.Lerp(0.6f, 0f, ease));
            colorAdj.contrast.Override(Mathf.Lerp(32f, 10f, ease));
            colorAdj.saturation.Override(Mathf.Lerp(-30f, 8f, ease));
            bloom.intensity.Override(Mathf.Lerp(startBloom, BaseBloomIntensity, ease));
            bloom.tint.Override(Color.Lerp(elementColor, Color.white, ease));
            chromatic.intensity.Override(Mathf.Lerp(startCA, 0f, ease));
            lens.intensity.Override(Mathf.Lerp(startLens, 0f, ease));
            vignette.intensity.Override(Mathf.Lerp(0.38f, BaseVignetteIntensity, ease));
            yield return null;
        }

        ResetBaseline();
        activePulse = null;
    }

    public void TriggerBreakthroughFlash()
    {
        TriggerImpactFrame(new Color(1f, 0.88f, 0.35f, 1f), 3.2f);
    }

    private void ResetBaseline()
    {
        if (bloom == null) return;
        bloom.intensity.Override(BaseBloomIntensity);
        bloom.tint.Override(Color.white);
        chromatic.intensity.Override(0f);
        lens.intensity.Override(0f);
        colorAdj.postExposure.Override(0f);
        colorAdj.saturation.Override(8f);
        colorAdj.contrast.Override(10f);
        vignette.intensity.Override(BaseVignetteIntensity);
    }

    private void OnDestroy()
    {
        if (profile != null) Destroy(profile);
    }
}
