using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Renders a live glowing golden Qi brushstroke in 3D Unity space while the user
/// traces air-drawn rune seals (POINTING / PINCH), and flashes a crisp radiant
/// 3D geometric glyph when a rune is recognized.
/// </summary>
public class RuneBrush3D : MonoBehaviour
{
    public static RuneBrush3D Instance { get; private set; }

    public float horizontalRange = 10f;
    public float verticalRange = 6.5f;
    public float brushZ = -1.2f;

    private LineRenderer brushLine;
    private Material brushMat;
    private readonly List<Vector3> points = new List<Vector3>(128);
    private bool wasDrawing = false;
    private float fadeTimer = 0f;

    private readonly Color goldBrush = new Color(1f, 0.86f, 0.25f, 1f);

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        Shader sprite = Shader.Find("Sprites/Default");
        brushMat = new Material(sprite != null ? sprite : Shader.Find("Universal Render Pipeline/Lit"));

        GameObject go = new GameObject("GoldenRuneBrush");
        go.transform.SetParent(transform, false);
        brushLine = go.AddComponent<LineRenderer>();
        brushLine.useWorldSpace = true;
        brushLine.sharedMaterial = brushMat;
        brushLine.startWidth = 0.14f;
        brushLine.endWidth = 0.04f;
        brushLine.numCapVertices = 4;
        brushLine.numCornerVertices = 4;
        brushLine.startColor = goldBrush;
        brushLine.endColor = new Color(1f, 0.55f, 0.1f, 0.85f);
        brushLine.positionCount = 0;
    }

    public void UpdateBrush(bool isDrawing, float drawX, float drawY)
    {
        if (isDrawing)
        {
            if (!wasDrawing)
            {
                points.Clear();
                fadeTimer = 0f;
                brushLine.startColor = goldBrush;
                brushLine.endColor = new Color(1f, 0.55f, 0.1f, 0.9f);
            }

            Vector3 worldPt = new Vector3(
                (drawX - 0.5f) * horizontalRange,
                (0.5f - drawY) * verticalRange + 0.5f,
                brushZ
            );

            if (points.Count == 0 || Vector3.Distance(points[points.Count - 1], worldPt) > 0.08f)
            {
                if (points.Count >= 120) points.RemoveAt(0);
                points.Add(worldPt);
                brushLine.positionCount = points.Count;
                brushLine.SetPositions(points.ToArray());
            }
        }
        else if (wasDrawing)
        {
            fadeTimer = 0.45f;
        }

        wasDrawing = isDrawing;
    }

    /// <summary>
    /// Flashes a crisp 3D geometric glyph when a rune is recognized.
    /// </summary>
    public void FlashRecognizedRune(string runeName, Vector3 origin, Color color)
    {
        if (string.IsNullOrEmpty(runeName) || runeName == "NONE") return;

        GameObject glyph = new GameObject($"RuneGlyph_{runeName}");
        glyph.transform.position = origin + Vector3.forward * 0.6f;

        LineRenderer lr = glyph.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.sharedMaterial = brushMat;
        lr.startWidth = 0.12f;
        lr.endWidth = 0.12f;
        lr.startColor = color;
        lr.endColor = color;

        Vector3[] pts = BuildGlyphPoints(runeName.ToUpper(), 1.5f, out bool loop);
        lr.loop = loop;
        lr.positionCount = pts.Length;
        lr.SetPositions(pts);

        RuneGlyphFlash flash = glyph.AddComponent<RuneGlyphFlash>();
        flash.Init(lr, color, 0.85f);
    }

    private Vector3[] BuildGlyphPoints(string rune, float r, out bool loop)
    {
        loop = true;
        switch (rune)
        {
            case "TRIANGLE":
                return new[]
                {
                    new Vector3(0f, r, 0f),
                    new Vector3(r * 0.866f, -r * 0.5f, 0f),
                    new Vector3(-r * 0.866f, -r * 0.5f, 0f)
                };
            case "SQUARE":
                return new[]
                {
                    new Vector3(-r * 0.7f, r * 0.7f, 0f),
                    new Vector3(r * 0.7f, r * 0.7f, 0f),
                    new Vector3(r * 0.7f, -r * 0.7f, 0f),
                    new Vector3(-r * 0.7f, -r * 0.7f, 0f)
                };
            case "STAR":
                var star = new Vector3[5];
                for (int i = 0; i < 5; i++)
                {
                    float a = (Mathf.PI / 2f) + i * 4f * Mathf.PI / 5f;
                    star[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
                }
                return star;
            case "SPIRAL":
                loop = false;
                var sp = new Vector3[36];
                for (int i = 0; i < 36; i++)
                {
                    float u = i / 35f;
                    float a = u * 4f * Mathf.PI;
                    float rad = r * (1f - 0.8f * u);
                    sp[i] = new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, 0f);
                }
                return sp;
            case "Z_SEAL":
                loop = false;
                return new[]
                {
                    new Vector3(-r * 0.8f, r * 0.8f, 0f),
                    new Vector3(r * 0.8f, r * 0.8f, 0f),
                    new Vector3(-r * 0.8f, -r * 0.8f, 0f),
                    new Vector3(r * 0.8f, -r * 0.8f, 0f)
                };
            default: // FIRE_CIRCLE
                var circ = new Vector3[32];
                for (int i = 0; i < 32; i++)
                {
                    float a = (i / 32f) * Mathf.PI * 2f;
                    circ[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
                }
                return circ;
        }
    }

    private void Update()
    {
        if (fadeTimer > 0f)
        {
            fadeTimer -= Time.deltaTime;
            float a = Mathf.Clamp01(fadeTimer / 0.45f);
            brushLine.startColor = new Color(goldBrush.r, goldBrush.g, goldBrush.b, a);
            brushLine.endColor = new Color(1f, 0.55f, 0.1f, a * 0.8f);
            if (fadeTimer <= 0f)
            {
                points.Clear();
                brushLine.positionCount = 0;
            }
        }
    }

    private void OnDestroy()
    {
        if (brushMat != null) Destroy(brushMat);
    }
}

public class RuneGlyphFlash : MonoBehaviour
{
    private LineRenderer lr;
    private Color col;
    private float dur;
    private float elapsed = 0f;

    public void Init(LineRenderer line, Color c, float duration)
    {
        lr = line;
        col = c;
        dur = duration;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        float p = elapsed / dur;
        if (p >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.45f, p);
        transform.Rotate(0f, 0f, 30f * Time.deltaTime, Space.Self);
        float a = 1f - p;
        Color c = new Color(col.r, col.g, col.b, a);
        lr.startColor = c;
        lr.endColor = c;
    }
}
