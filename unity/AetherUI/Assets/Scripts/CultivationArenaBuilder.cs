using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Procedurally constructs a lightweight Chinese Donghua Cultivation Arena
/// (floating Jade/Obsidian altar, 8 Bagua Spirit Pillars, cosmic night atmosphere,
/// ambient Qi wisps, and an interactive Spirit Core target).
/// Optimized for 60 FPS on integrated laptop GPUs (Intel Iris Xe).
/// </summary>
public class CultivationArenaBuilder : MonoBehaviour
{
    public static CultivationArenaBuilder Instance { get; private set; }

    public SpiritCoreTarget SpiritCore { get; private set; }
    private readonly List<Renderer> pillarCrystalRenderers = new List<Renderer>();
    private readonly List<Transform> pillarCrystals = new List<Transform>();
    private MaterialPropertyBlock crystalMpb;
    private Color currentPulseColor = new Color(0.25f, 0.85f, 1f, 1f);
    private float pulseStrength = 0f;

    private Material obsidianMat;
    private Material jadeTrimMat;
    private Material crystalBaseMat;
    private Material lineGlowMat;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        crystalMpb = new MaterialPropertyBlock();
        ConfigureAtmosphere();
        CreateSharedMaterials();
        BuildFloatingAltar();
        BuildBaguaPillars();
        BuildAmbientQiMotes();
        BuildSpiritCore();
    }

    private void ConfigureAtmosphere()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.025f, 0.03f, 0.075f, 1f);
            // Position camera slightly elevated looking across the orb toward the Spirit Core
            cam.transform.position = new Vector3(0f, 1.8f, -9.5f);
            cam.transform.LookAt(new Vector3(0f, 0.3f, 4f));
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.03f, 0.035f, 0.09f, 1f);
        RenderSettings.fogDensity = 0.022f;
        RenderSettings.ambientLight = new Color(0.14f, 0.16f, 0.28f, 1f);
    }

    private void CreateSharedMaterials()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Shader sprite = Shader.Find("Sprites/Default");

        obsidianMat = new Material(lit);
        obsidianMat.SetColor("_BaseColor", new Color(0.07f, 0.08f, 0.13f, 1f));
        obsidianMat.SetColor("_Color", new Color(0.07f, 0.08f, 0.13f, 1f));
        obsidianMat.SetFloat("_Smoothness", 0.55f);

        jadeTrimMat = new Material(lit);
        jadeTrimMat.SetColor("_BaseColor", new Color(0.12f, 0.45f, 0.48f, 1f));
        jadeTrimMat.SetColor("_Color", new Color(0.12f, 0.45f, 0.48f, 1f));
        jadeTrimMat.EnableKeyword("_EMISSION");
        jadeTrimMat.SetColor("_EmissionColor", new Color(0.15f, 0.75f, 0.85f) * 1.4f);

        crystalBaseMat = new Material(lit);
        crystalBaseMat.SetColor("_BaseColor", new Color(0.3f, 0.85f, 1f, 1f));
        crystalBaseMat.SetColor("_Color", new Color(0.3f, 0.85f, 1f, 1f));
        crystalBaseMat.EnableKeyword("_EMISSION");
        crystalBaseMat.SetColor("_EmissionColor", new Color(0.3f, 0.85f, 1f) * 2.2f);

        lineGlowMat = new Material(sprite != null ? sprite : lit);
    }

    private void BuildFloatingAltar()
    {
        GameObject altarRoot = new GameObject("CultivationAltar");
        altarRoot.transform.SetParent(transform, false);

        // Main obsidian disc platform
        GameObject baseDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseDisc.name = "AltarBase";
        baseDisc.transform.SetParent(altarRoot.transform, false);
        baseDisc.transform.position = new Vector3(0f, -2.8f, 2.5f);
        baseDisc.transform.localScale = new Vector3(17f, 0.35f, 17f);
        if (baseDisc.TryGetComponent<Collider>(out Collider c1)) Destroy(c1);
        baseDisc.GetComponent<Renderer>().sharedMaterial = obsidianMat;

        // Raised inner jade dais
        GameObject innerDais = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        innerDais.name = "InnerJadeDais";
        innerDais.transform.SetParent(altarRoot.transform, false);
        innerDais.transform.position = new Vector3(0f, -2.35f, 2.5f);
        innerDais.transform.localScale = new Vector3(10.5f, 0.12f, 10.5f);
        if (innerDais.TryGetComponent<Collider>(out Collider c2)) Destroy(c2);
        innerDais.GetComponent<Renderer>().sharedMaterial = jadeTrimMat;

        // Glowing golden Bagua floor rim lines
        AddFloorOctagon(altarRoot.transform, new Vector3(0f, -2.2f, 2.5f), 8.2f, new Color(1f, 0.82f, 0.32f, 0.85f), 0.08f);
        AddFloorOctagon(altarRoot.transform, new Vector3(0f, -2.2f, 2.5f), 5.3f, new Color(0.25f, 0.9f, 1f, 0.75f), 0.05f);
    }

    private void AddFloorOctagon(Transform parent, Vector3 center, float radius, Color color, float width)
    {
        GameObject go = new GameObject("AltarRuneRim");
        go.transform.SetParent(parent, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 8;
        lr.startWidth = width;
        lr.endWidth = width;
        lr.sharedMaterial = lineGlowMat;
        lr.startColor = color;
        lr.endColor = color;

        for (int i = 0; i < 8; i++)
        {
            float angle = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
    }

    private void BuildBaguaPillars()
    {
        GameObject pillarsRoot = new GameObject("BaguaSpiritPillars");
        pillarsRoot.transform.SetParent(transform, false);

        Vector3 arenaCenter = new Vector3(0f, -2.5f, 2.5f);
        float radius = 10.5f;

        for (int i = 0; i < 8; i++)
        {
            float angle = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            Vector3 basePos = arenaCenter + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);

            // Skip pillars directly blocking camera view at the rear
            if (basePos.z < -5.5f) continue;

            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = $"SpiritPillar_{i}";
            pillar.transform.SetParent(pillarsRoot.transform, false);
            pillar.transform.position = basePos + Vector3.up * 2.6f;
            pillar.transform.localScale = new Vector3(0.65f, 2.8f, 0.65f);
            if (pillar.TryGetComponent<Collider>(out Collider col)) Destroy(col);
            pillar.GetComponent<Renderer>().sharedMaterial = obsidianMat;

            // Glowing jade collar ring
            GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            collar.transform.SetParent(pillar.transform, false);
            collar.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            collar.transform.localScale = new Vector3(1.25f, 0.06f, 1.25f);
            if (collar.TryGetComponent<Collider>(out Collider cCol)) Destroy(cCol);
            collar.GetComponent<Renderer>().sharedMaterial = jadeTrimMat;

            // Floating Spirit Crystal above pillar
            GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crystal.name = $"SpiritCrystal_{i}";
            crystal.transform.SetParent(pillarsRoot.transform, false);
            crystal.transform.position = basePos + Vector3.up * 6.1f;
            crystal.transform.localScale = new Vector3(0.45f, 0.75f, 0.45f);
            crystal.transform.rotation = Quaternion.Euler(45f, i * 45f, 45f);
            if (crystal.TryGetComponent<Collider>(out Collider crCol)) Destroy(crCol);

            Renderer crRen = crystal.GetComponent<Renderer>();
            crRen.sharedMaterial = crystalBaseMat;
            pillarCrystalRenderers.Add(crRen);
            pillarCrystals.Add(crystal.transform);
        }
    }

    private void BuildAmbientQiMotes()
    {
        GameObject motesObj = new GameObject("AmbientQiMotes");
        motesObj.transform.SetParent(transform, false);
        motesObj.transform.position = new Vector3(0f, -2.5f, 2.5f);

        ParticleSystem ps = motesObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.maxParticles = 60;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.25f, 0.9f, 1f, 0.65f),
            new Color(1f, 0.84f, 0.35f, 0.65f)
        );
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 8f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 10f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = lineGlowMat;
    }

    private void BuildSpiritCore()
    {
        GameObject coreObj = new GameObject("SpiritCoreTarget");
        coreObj.transform.SetParent(transform, false);
        coreObj.transform.position = new Vector3(0f, 0.6f, 7.5f);
        SpiritCore = coreObj.AddComponent<SpiritCoreTarget>();
        SpiritCore.Initialize(crystalBaseMat, jadeTrimMat, lineGlowMat);
    }

    public void PulseArena(Color elementColor)
    {
        currentPulseColor = elementColor;
        pulseStrength = 1.0f;
    }

    private void Update()
    {
        float t = Time.time;
        pulseStrength = Mathf.Max(0f, pulseStrength - Time.deltaTime * 1.4f);

        Color baseCol = new Color(0.25f, 0.85f, 1f, 1f);
        Color activeCol = Color.Lerp(baseCol, currentPulseColor, pulseStrength);

        for (int i = 0; i < pillarCrystals.Count; i++)
        {
            Transform tr = pillarCrystals[i];
            if (tr == null) continue;
            tr.Rotate(0f, 35f * Time.deltaTime, 0f, Space.World);
            Vector3 p = tr.position;
            p.y = 3.6f + Mathf.Sin(t * 1.8f + i) * 0.22f;
            tr.position = p;

            Renderer ren = pillarCrystalRenderers[i];
            if (ren != null)
            {
                ren.GetPropertyBlock(crystalMpb);
                crystalMpb.SetColor("_BaseColor", activeCol);
                crystalMpb.SetColor("_EmissionColor", activeCol * (1.8f + pulseStrength * 2.5f));
                ren.SetPropertyBlock(crystalMpb);
            }
        }
    }

    private void OnDestroy()
    {
        if (obsidianMat != null) Destroy(obsidianMat);
        if (jadeTrimMat != null) Destroy(jadeTrimMat);
        if (crystalBaseMat != null) Destroy(crystalBaseMat);
        if (lineGlowMat != null) Destroy(lineGlowMat);
    }
}

/// <summary>
/// Interactive floating Spirit Core target in the Donghua arena.
/// Reacts to incoming spells with recoil, HDR flash, shockwave rings, and hit combo tracking.
/// </summary>
public class SpiritCoreTarget : MonoBehaviour
{
    public int TotalHits { get; private set; } = 0;
    public string LastHitSpell { get; private set; } = "NONE";

    private Transform coreCrystal;
    private Transform outerRing;
    private Transform innerRing;
    private Renderer coreRenderer;
    private MaterialPropertyBlock mpb;
    private Material lineMat;

    private Vector3 restPos;
    private Vector3 recoilOffset = Vector3.zero;
    private Color flashColor = new Color(0.3f, 0.85f, 1f, 1f);
    private float flashTimer = 0f;

    public void Initialize(Material coreMat, Material ringMat, Material glowLineMat)
    {
        restPos = transform.position;
        mpb = new MaterialPropertyBlock();
        lineMat = glowLineMat;

        // Faceted glowing core
        GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crystal.name = "SpiritCoreCrystal";
        crystal.transform.SetParent(transform, false);
        crystal.transform.localScale = new Vector3(1.15f, 1.45f, 1.15f);
        crystal.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
        if (crystal.TryGetComponent<Collider>(out Collider c)) Destroy(c);
        coreRenderer = crystal.GetComponent<Renderer>();
        coreRenderer.sharedMaterial = coreMat;
        coreCrystal = crystal.transform;

        // Counter-rotating containment rings (LineRenderers)
        outerRing = CreateRing("CoreOuterRing", 1.85f, new Color(1f, 0.84f, 0.3f, 0.9f), 0.06f);
        innerRing = CreateRing("CoreInnerRing", 1.35f, new Color(0.25f, 0.9f, 1f, 0.85f), 0.045f);
    }

    private Transform CreateRing(string ringName, float radius, Color col, float width)
    {
        GameObject go = new GameObject(ringName);
        go.transform.SetParent(transform, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        int segs = 32;
        lr.positionCount = segs;
        lr.startWidth = width;
        lr.endWidth = width;
        lr.sharedMaterial = lineMat;
        lr.startColor = col;
        lr.endColor = col;

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }
        return go.transform;
    }

    public void OnSpellHit(string spellName, Color elementColor, float power)
    {
        TotalHits++;
        LastHitSpell = spellName;
        flashColor = elementColor;
        flashTimer = 0.65f;

        // Recoil backward and wobble
        recoilOffset = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.2f, 0.3f), Mathf.Clamp(power * 0.45f, 0.3f, 1.4f));

        // Spawn impact resonance ring
        SpawnImpactRing(elementColor, Mathf.Clamp(power, 1f, 3f));

        if (CultivationArenaBuilder.Instance != null)
        {
            CultivationArenaBuilder.Instance.PulseArena(elementColor);
        }
    }

    private void SpawnImpactRing(Color col, float scale)
    {
        GameObject go = new GameObject("ImpactShockwaveRing");
        go.transform.position = transform.position;
        ImpactRingWave wave = go.AddComponent<ImpactRingWave>();
        wave.Init(col, scale, lineMat);
    }

    private void Update()
    {
        float t = Time.time;
        recoilOffset = Vector3.Lerp(recoilOffset, Vector3.zero, Time.deltaTime * 6f);
        transform.position = restPos + recoilOffset + new Vector3(0f, Mathf.Sin(t * 2f) * 0.18f, 0f);

        if (coreCrystal != null)
        {
            coreCrystal.Rotate(18f * Time.deltaTime, 42f * Time.deltaTime, 12f * Time.deltaTime, Space.Self);
        }
        if (outerRing != null)
        {
            outerRing.Rotate(25f * Time.deltaTime, 40f * Time.deltaTime, 15f * Time.deltaTime, Space.Self);
        }
        if (innerRing != null)
        {
            innerRing.Rotate(-45f * Time.deltaTime, -20f * Time.deltaTime, 30f * Time.deltaTime, Space.Self);
        }

        if (coreRenderer != null)
        {
            flashTimer = Mathf.Max(0f, flashTimer - Time.deltaTime);
            float f = flashTimer / 0.65f;
            Color baseCol = new Color(0.28f, 0.85f, 1f, 1f);
            Color c = Color.Lerp(baseCol, flashColor, f);
            coreRenderer.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_EmissionColor", c * (2.0f + f * 3.5f));
            coreRenderer.SetPropertyBlock(mpb);
        }
    }
}

/// <summary>
/// Expanding glowing LineRenderer shockwave ring when a spell hits the Spirit Core.
/// </summary>
public class ImpactRingWave : MonoBehaviour
{
    private LineRenderer lr;
    private Color baseColor;
    private float maxRadius;
    private float elapsed = 0f;
    private const float Duration = 0.45f;
    private const int Segs = 28;

    public void Init(Color col, float scale, Material mat)
    {
        baseColor = col;
        maxRadius = 2.2f * scale;
        lr = gameObject.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.positionCount = Segs;
        lr.sharedMaterial = mat;
        lr.startWidth = 0.12f;
        lr.endWidth = 0.12f;
        UpdateRing(0.4f, 1f);
    }

    private void UpdateRing(float r, float alpha)
    {
        Color c = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
        lr.startColor = c;
        lr.endColor = c;
        lr.startWidth = 0.14f * alpha;
        lr.endWidth = 0.14f * alpha;
        for (int i = 0; i < Segs; i++)
        {
            float a = (i / (float)Segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
        }
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float p = elapsed / Duration;
        if (p >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        UpdateRing(Mathf.Lerp(0.5f, maxRadius, p), 1f - p);
    }
}
