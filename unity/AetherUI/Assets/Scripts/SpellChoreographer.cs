using UnityEngine;
using System.Collections;

/// <summary>
/// 4-Phase Donghua Spell Choreography Engine (Anticipation -> Release -> Impact -> Aftermath).
/// Drives textured HLSL Bagua/Lotus formations with sequential rune reveal,
/// Nine-Sword Flying Arrays, Ink-Splash Impact Decals, Hit-Stop, and Wuxing Realm XP.
/// </summary>
public class SpellChoreographer : MonoBehaviour
{
    public static SpellChoreographer Instance { get; private set; }

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
    }

    public void CastChoreographedSpell(string spellName, Vector3 origin, float intensity)
    {
        StartCoroutine(SpellSequenceRoutine(spellName.ToUpper(), origin, Mathf.Clamp(intensity, 0.8f, 3.5f)));
    }

    private IEnumerator SpellSequenceRoutine(string spell, Vector3 origin, float intensity)
    {
        WuxingElement element = SpellMaterialLibrary.GetSpellElement(spell);
        Color col = SpellMaterialLibrary.GetElementColor(element);
        bool useLotus = (spell == "FIREBALL" || spell == "HEAL" || spell == "MAGIC_FORMATION");
        bool isGroundSpell = (spell == "HEAL" || spell == "AURA" || spell == "MAGIC_FORMATION" || spell == "EARTHQUAKE");

        // ── PHASE 1: ANTICIPATION (Xuli) ─────────────────────────────────
        float antDur = (spell == "DRAGON_SUMMON" || spell == "MAGIC_FORMATION" || spell == "LIGHTNING") ? 0.36f : 0.22f;

        if (DonghuaPostFX.Instance != null)
        {
            DonghuaPostFX.Instance.TriggerAnticipation(antDur, col);
        }

        // Spawn textured HLSL formation quad with sequential rune reveal (0 -> 1)
        Vector3 formPos = isGroundSpell ? new Vector3(origin.x * 0.3f, -2.08f, 2.5f) : origin + Vector3.forward * 0.35f;
        Quaternion formRot = isGroundSpell ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
        float formRadius = isGroundSpell ? 6.5f : 3.2f;
        SpawnTexturedFormationQuad(formPos, formRot, col, formRadius, antDur, 1.8f, useLotus);

        // Inward Qi suction burst
        SpawnQiSuctionSparks(origin, col, 14, antDur);

        yield return new WaitForSeconds(antDur);

        // ── PHASE 2: RELEASE ─────────────────────────────────────────────
        if (CinematicCameraDirector.Instance != null)
        {
            CinematicCameraDirector.Instance.TriggerReleaseKick(intensity);
        }

        Vector3 targetPos = (CultivationArenaBuilder.Instance != null && CultivationArenaBuilder.Instance.SpiritCore != null)
            ? CultivationArenaBuilder.Instance.SpiritCore.transform.position
            : origin + Vector3.forward * 7f;

        if (spell == "ENERGY_SLASH")
        {
            // Signature Donghua 5-Sword Flying Array fanning out and firing sequentially!
            StartCoroutine(SpawnFlyingSwordArray(origin, targetPos, col, intensity));
        }
        else if (spell == "SHIELD" || spell == "BARRIER")
        {
            SpawnFresnelBaguaDome(origin + Vector3.forward * 1.4f, col, intensity);
        }
        else if (spell == "LIGHTNING")
        {
            // Overhead sky formation before lightning impact
            SpawnTexturedFormationQuad(targetPos + Vector3.up * 6.5f, Quaternion.Euler(90f, 0f, 0f), col, 5.5f, 0.15f, 1.3f, false);
        }

        // Delegate core 3D spell geometry to SpellEffectsManager
        if (SpellEffectsManager.Instance != null)
        {
            SpellEffectsManager.Instance.CastSpell(spell, origin, intensity);
        }

        // ── PHASE 3: IMPACT (Dajigan — Hit-Stop + Ink Splash + PostFX) ──
        float impactDelay = (spell == "FIREBALL" || spell == "ENERGY_SLASH") ? 0.28f : 0.08f;
        yield return new WaitForSeconds(impactDelay);

        TriggerDonghuaImpact(targetPos, spell, element, col, intensity);
    }

    public void TriggerDonghuaImpact(Vector3 hitPos, string spell, WuxingElement element, Color col, float intensity)
    {
        if (CinematicCameraDirector.Instance != null)
        {
            CinematicCameraDirector.Instance.TriggerHitStop(0.06f);
            CinematicCameraDirector.Instance.AddTrauma(Mathf.Clamp(intensity * 0.3f, 0.3f, 0.85f));
        }

        if (DonghuaPostFX.Instance != null)
        {
            DonghuaPostFX.Instance.TriggerImpactFrame(col, intensity);
        }

        // Calligraphic Ink-Splash Impact Burst billboard at target
        SpawnInkImpactBillboard(hitPos, col, Mathf.Clamp(intensity * 2.2f, 2.5f, 5.5f));

        // Award Cultivation Realm Qi XP
        if (CultivationRealmManager.Instance != null)
        {
            CultivationRealmManager.Instance.AwardCastXP(spell, element, intensity);
        }
    }

    private void SpawnTexturedFormationQuad(Vector3 pos, Quaternion rot, Color col, float size, float revealDur, float holdDur, bool useLotus)
    {
        if (SpellMaterialLibrary.Instance == null) return;
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = useLotus ? "DonghuaLotusFormation" : "DonghuaBaguaFormation";
        quad.transform.position = pos;
        quad.transform.rotation = rot;
        quad.transform.localScale = Vector3.one * size;
        if (quad.TryGetComponent<Collider>(out Collider c)) Destroy(c);

        Renderer ren = quad.GetComponent<Renderer>();
        ren.sharedMaterial = SpellMaterialLibrary.Instance.GetFormationMaterial(useLotus);

        var anim = quad.AddComponent<TexturedFormationAnimator>();
        anim.Init(col, revealDur, holdDur);
    }

    private void SpawnInkImpactBillboard(Vector3 pos, Color col, float size)
    {
        if (SpellMaterialLibrary.Instance == null) return;
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "InkSplashImpact";
        quad.transform.position = pos + Vector3.back * 0.5f;
        quad.transform.localScale = Vector3.one * size;
        if (quad.TryGetComponent<Collider>(out Collider c)) Destroy(c);

        Renderer ren = quad.GetComponent<Renderer>();
        ren.sharedMaterial = SpellMaterialLibrary.Instance.GetInkImpactMaterial();

        var anim = quad.AddComponent<InkImpactAnimator>();
        anim.Init(col, 0.28f);
    }

    private void SpawnFresnelBaguaDome(Vector3 pos, Color col, float intensity)
    {
        if (SpellMaterialLibrary.Instance == null) return;
        GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dome.name = "FresnelBaguaDome";
        dome.transform.position = pos;
        dome.transform.localScale = new Vector3(3.2f, 3.2f, 1.1f) * Mathf.Clamp(intensity * 0.7f, 0.9f, 1.6f);
        if (dome.TryGetComponent<Collider>(out Collider c)) Destroy(c);

        Renderer ren = dome.GetComponent<Renderer>();
        ren.sharedMaterial = SpellMaterialLibrary.Instance.GetFresnelShieldMaterial();

        var mpb = new MaterialPropertyBlock();
        mpb.SetColor("_Color", col);
        ren.SetPropertyBlock(mpb);
        Destroy(dome, 2.2f);
    }

    private IEnumerator SpawnFlyingSwordArray(Vector3 origin, Vector3 targetPos, Color col, float intensity)
    {
        int swordCount = 5;
        GameObject[] swords = new GameObject[swordCount];
        Material mat = SpellEffectsManager.Instance != null
            ? SpellEffectsManager.Instance.CreateSpellMaterial(col, true, true)
            : null;

        // Fan out 5 Daoist flying swords in a halo arc behind the orb
        for (int i = 0; i < swordCount; i++)
        {
            float angle = Mathf.Lerp(-65f, 65f, i / (float)(swordCount - 1)) * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Sin(angle) * 2.4f, Mathf.Cos(angle) * 1.8f + 0.4f, -0.4f);

            GameObject sword = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sword.name = $"FlyingDaoSword_{i}";
            sword.transform.position = origin + offset;
            sword.transform.localScale = new Vector3(0.09f, 0.09f, 1.6f);
            sword.transform.LookAt(targetPos);
            if (sword.TryGetComponent<Collider>(out Collider c)) Destroy(c);

            if (mat != null) sword.GetComponent<Renderer>().sharedMaterial = mat;

            TrailRenderer tr = sword.AddComponent<TrailRenderer>();
            tr.startWidth = 0.14f;
            tr.endWidth = 0f;
            tr.time = 0.25f;
            if (mat != null) tr.sharedMaterial = mat;
            tr.startColor = col;
            tr.endColor = new Color(col.r, col.g, col.b, 0f);

            swords[i] = sword;
        }

        // Launch swords sequentially in rapid Donghua volley!
        for (int i = 0; i < swordCount; i++)
        {
            if (swords[i] != null)
            {
                ProjectileMovement pm = swords[i].AddComponent<ProjectileMovement>();
                pm.direction = (targetPos - swords[i].transform.position).normalized;
                pm.speed = 28f;
                pm.lifeTime = 1.0f;
                pm.burstColor = col;
                pm.spellName = "ENERGY_SLASH";
                pm.power = intensity * 0.7f;
            }
            yield return new WaitForSeconds(0.055f);
        }
    }

    private void SpawnQiSuctionSparks(Vector3 center, Color col, int count, float duration)
    {
        Material mat = SpellEffectsManager.Instance != null
            ? SpellEffectsManager.Instance.CreateSpellMaterial(col, true, true)
            : null;

        for (int i = 0; i < count; i++)
        {
            GameObject spark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Vector3 dir = Random.onUnitSphere;
            spark.transform.position = center + dir * Random.Range(2.2f, 3.8f);
            spark.transform.localScale = Vector3.one * Random.Range(0.06f, 0.12f);
            if (spark.TryGetComponent<Collider>(out Collider c)) Destroy(c);
            if (mat != null) spark.GetComponent<Renderer>().sharedMaterial = mat;

            var suction = spark.AddComponent<QiSuctionParticle>();
            suction.target = center;
            suction.duration = duration;
        }
    }
}

public class TexturedFormationAnimator : MonoBehaviour
{
    private Renderer ren;
    private MaterialPropertyBlock mpb;
    private Color baseColor;
    private float revealDur;
    private float totalDur;
    private float elapsed = 0f;

    public void Init(Color col, float revealDuration, float holdDuration)
    {
        ren = GetComponent<Renderer>();
        mpb = new MaterialPropertyBlock();
        baseColor = col;
        revealDur = Mathf.Max(0.08f, revealDuration);
        totalDur = revealDur + Mathf.Max(0.3f, holdDuration);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= totalDur)
        {
            Destroy(gameObject);
            return;
        }

        float reveal = Mathf.Clamp01(elapsed / revealDur);
        float fadeStart = totalDur * 0.7f;
        float alpha = elapsed > fadeStart ? 1f - ((elapsed - fadeStart) / (totalDur - fadeStart)) : 1f;

        Color c = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
        ren.GetPropertyBlock(mpb);
        mpb.SetColor("_Color", c);
        mpb.SetFloat("_Reveal", reveal);
        ren.SetPropertyBlock(mpb);
    }
}

public class InkImpactAnimator : MonoBehaviour
{
    private Renderer ren;
    private MaterialPropertyBlock mpb;
    private Color baseColor;
    private float duration;
    private float elapsed = 0f;
    private Vector3 startScale;

    public void Init(Color col, float dur)
    {
        ren = GetComponent<Renderer>();
        mpb = new MaterialPropertyBlock();
        baseColor = col;
        duration = dur;
        startScale = transform.localScale;
        transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
    }

    private void Update()
    {
        elapsed += Time.unscaledDeltaTime;
        float p = elapsed / duration;
        if (p >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        transform.localScale = startScale * Mathf.Lerp(0.55f, 1.45f, p);
        Color c = new Color(baseColor.r, baseColor.g, baseColor.b, 1f - p);
        ren.GetPropertyBlock(mpb);
        mpb.SetColor("_Color", c);
        ren.SetPropertyBlock(mpb);
    }
}

public class QiSuctionParticle : MonoBehaviour
{
    public Vector3 target;
    public float duration = 0.3f;
    private Vector3 startPos;
    private float elapsed = 0f;

    private void Start() => startPos = transform.position;

    private void Update()
    {
        elapsed += Time.deltaTime;
        float p = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
        transform.position = Vector3.Lerp(startPos, target, p * p);
        transform.localScale = Vector3.one * Mathf.Lerp(0.10f, 0.01f, p);
        if (p >= 1f) Destroy(gameObject);
    }
}
