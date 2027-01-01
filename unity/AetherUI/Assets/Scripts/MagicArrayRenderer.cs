using UnityEngine;

/// <summary>
/// Procedural Chinese Donghua Daoist / Bagua Magic Array renderer.
/// Generates crisp, multi-tier rotating geometric formations (circles, Bagua octagons,
/// inscribed 6-point hexagram stars, and rune tick rings) using lightweight LineRenderers.
/// </summary>
public class MagicArrayRenderer : MonoBehaviour
{
    public static MagicArrayRenderer Instance { get; private set; }

    private Material lineMat;
    private GameObject liveFormationRoot;
    private Transform outerLayer;
    private Transform midLayer;
    private Transform innerLayer;
    private LineRenderer[] liveLines;

    private float targetScale = 0f;
    private float currentScale = 0f;
    private float spinMultiplier = 1f;
    private Color currentColor = new Color(1f, 0.84f, 0.3f, 1f);

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        Shader sprite = Shader.Find("Sprites/Default");
        lineMat = new Material(sprite != null ? sprite : Shader.Find("Universal Render Pipeline/Lit"));

        BuildLiveFormation();
    }

    private void BuildLiveFormation()
    {
        liveFormationRoot = CreateFormationObject("LiveQiFormation", 1.8f, currentColor, out outerLayer, out midLayer, out innerLayer, out liveLines);
        liveFormationRoot.transform.SetParent(transform, false);
        liveFormationRoot.transform.localScale = Vector3.zero;
    }

    /// <summary>
    /// Updates the persistent Qi-charging magic array around the GestureOrb.
    /// </summary>
    public void UpdateQiState(string state, string activeSpell, float qiLevel, Vector3 centerPos, Color spellColor)
    {
        if (liveFormationRoot == null) return;

        liveFormationRoot.transform.position = Vector3.Lerp(liveFormationRoot.transform.position, centerPos, Time.deltaTime * 14f);
        currentColor = Color.Lerp(currentColor, spellColor, Time.deltaTime * 8f);

        switch (state)
        {
            case "PREPARING":
                targetScale = 0.75f;
                spinMultiplier = 1.2f;
                break;
            case "GATHERING_QI":
                targetScale = 1.0f + Mathf.Clamp01(qiLevel / 40f) * 0.45f;
                spinMultiplier = 2.2f;
                break;
            case "CHARGING":
                targetScale = 1.55f;
                spinMultiplier = 3.8f;
                break;
            case "CASTING":
                targetScale = 1.85f;
                spinMultiplier = 5.0f;
                break;
            default:
                targetScale = 0f;
                spinMultiplier = 0.8f;
                break;
        }
    }

    /// <summary>
    /// Spawns a dramatic temporary Bagua / Daoist Magic Array at any world position and orientation.
    /// </summary>
    public void SpawnTransientArray(Vector3 position, Quaternion rotation, Color color, float radius, float duration)
    {
        GameObject arr = CreateFormationObject("DonghuaMagicArray", radius, color, out Transform outer, out Transform mid, out Transform inner, out LineRenderer[] lines);
        arr.transform.position = position;
        arr.transform.rotation = rotation;

        TransientArrayAnimator anim = arr.AddComponent<TransientArrayAnimator>();
        anim.Init(outer, mid, inner, lines, color, duration);
    }

    private GameObject CreateFormationObject(
        string objName,
        float radius,
        Color color,
        out Transform outer,
        out Transform mid,
        out Transform inner,
        out LineRenderer[] allLines)
    {
        GameObject root = new GameObject(objName);

        // Layer 1: Outer Circle + Bagua Octagon
        GameObject outerGo = new GameObject("OuterBagua");
        outerGo.transform.SetParent(root.transform, false);
        outer = outerGo.transform;

        LineRenderer outerCircle = AddPolygon(outer, "OuterCircle", 40, radius, 0f, color, 0.055f);
        LineRenderer outerOct = AddPolygon(outer, "BaguaOctagon", 8, radius * 0.94f, 22.5f, color, 0.045f);

        // Layer 2: Counter-rotating 6-Point Daoist Hexagram (2 triangles) + mid circle
        GameObject midGo = new GameObject("MidHexagram");
        midGo.transform.SetParent(root.transform, false);
        mid = midGo.transform;

        LineRenderer midCircle = AddPolygon(mid, "MidCircle", 36, radius * 0.72f, 0f, color, 0.04f);
        LineRenderer triA = AddPolygon(mid, "HexTriA", 3, radius * 0.71f, 0f, color, 0.05f);
        LineRenderer triB = AddPolygon(mid, "HexTriB", 3, radius * 0.71f, 60f, color, 0.05f);

        // Layer 3: Inner Square + Core Ring
        GameObject innerGo = new GameObject("InnerCore");
        innerGo.transform.SetParent(root.transform, false);
        inner = innerGo.transform;

        LineRenderer innerSq = AddPolygon(inner, "InnerSquare", 4, radius * 0.42f, 45f, color, 0.04f);
        LineRenderer innerRing = AddPolygon(inner, "InnerRing", 24, radius * 0.28f, 0f, color, 0.035f);

        allLines = new LineRenderer[] { outerCircle, outerOct, midCircle, triA, triB, innerSq, innerRing };
        return root;
    }

    private LineRenderer AddPolygon(Transform parent, string name, int sides, float radius, float angleOffsetDeg, Color col, float width)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.positionCount = sides;
        lr.startWidth = width;
        lr.endWidth = width;
        lr.sharedMaterial = lineMat;
        lr.startColor = col;
        lr.endColor = col;

        for (int i = 0; i < sides; i++)
        {
            float a = (i / (float)sides) * Mathf.PI * 2f + angleOffsetDeg * Mathf.Deg2Rad;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }
        return lr;
    }

    private void Update()
    {
        if (liveFormationRoot == null) return;

        currentScale = Mathf.Lerp(currentScale, targetScale, Time.deltaTime * 8f);
        liveFormationRoot.transform.localScale = Vector3.one * currentScale;

        bool visible = currentScale > 0.03f;
        if (liveFormationRoot.activeSelf != visible)
        {
            liveFormationRoot.SetActive(visible);
        }

        if (!visible) return;

        float dt = Time.deltaTime * spinMultiplier;
        outerLayer.Rotate(0f, 0f, 28f * dt, Space.Self);
        midLayer.Rotate(0f, 0f, -52f * dt, Space.Self);
        innerLayer.Rotate(0f, 0f, 85f * dt, Space.Self);

        if (liveLines != null)
        {
            for (int i = 0; i < liveLines.Length; i++)
            {
                liveLines[i].startColor = currentColor;
                liveLines[i].endColor = currentColor;
            }
        }
    }

    private void OnDestroy()
    {
        if (lineMat != null) Destroy(lineMat);
    }
}

/// <summary>
/// Animates scale-in, counter-rotation, and fade-out for transient Bagua Magic Arrays.
/// </summary>
public class TransientArrayAnimator : MonoBehaviour
{
    private Transform outer, mid, inner;
    private LineRenderer[] lines;
    private Color baseColor;
    private float duration;
    private float elapsed = 0f;

    public void Init(Transform o, Transform m, Transform i, LineRenderer[] l, Color c, float dur)
    {
        outer = o;
        mid = m;
        inner = i;
        lines = l;
        baseColor = c;
        duration = Mathf.Max(0.2f, dur);
        transform.localScale = Vector3.zero;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float p = elapsed / duration;
        if (p >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        // Fast pop-in, steady hold, smooth dissolve
        float scale = p < 0.15f ? Mathf.Lerp(0.1f, 1.0f, p / 0.15f) : (1.0f + p * 0.18f);
        transform.localScale = Vector3.one * scale;

        float alpha = p > 0.7f ? 1f - ((p - 0.7f) / 0.3f) : 1f;
        Color c = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
        if (lines != null)
        {
            for (int k = 0; k < lines.Length; k++)
            {
                if (lines[k] != null)
                {
                    lines[k].startColor = c;
                    lines[k].endColor = c;
                }
            }
        }

        if (outer != null) outer.Rotate(0f, 0f, 40f * Time.deltaTime, Space.Self);
        if (mid != null) mid.Rotate(0f, 0f, -75f * Time.deltaTime, Space.Self);
        if (inner != null) inner.Rotate(0f, 0f, 110f * Time.deltaTime, Space.Self);
    }
}
