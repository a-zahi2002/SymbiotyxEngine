using UnityEngine;

/// <summary>
/// Luminous Spectral Qi Hand avatar in Unity 3D space.
/// Renders all 21 MediaPipe hand landmarks as glowing Qi joints and calligraphic
/// finger energy chains anchored around the GestureOrb, tinted by the active Wuxing element.
/// </summary>
public class SpectralQiHand : MonoBehaviour
{
    public static SpectralQiHand Instance { get; private set; }

    public float handScale = 6.5f;

    private GameObject handRoot;
    private Transform[] joints = new Transform[21];
    private Renderer[] jointRenderers = new Renderer[21];
    private LineRenderer[] chains;
    private Material jointMat;
    private Material lineMat;
    private MaterialPropertyBlock mpb;

    private Vector3[] targetPositions = new Vector3[21];
    private bool isVisible = false;
    private Color currentColor = new Color(0.25f, 0.9f, 1f, 1f);

    // 5 finger chains + palm base loop
    private static readonly int[][] FingerChains = new int[][]
    {
        new[] { 0, 1, 2, 3, 4 },         // Thumb
        new[] { 0, 5, 6, 7, 8 },         // Index
        new[] { 0, 9, 10, 11, 12 },      // Middle
        new[] { 0, 13, 14, 15, 16 },     // Ring
        new[] { 0, 17, 18, 19, 20 },     // Pinky
        new[] { 5, 9, 13, 17 }           // Knuckle bridge
    };

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        mpb = new MaterialPropertyBlock();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Shader sprite = Shader.Find("Sprites/Default");

        jointMat = new Material(lit);
        jointMat.SetColor("_BaseColor", currentColor);
        jointMat.EnableKeyword("_EMISSION");
        jointMat.SetColor("_EmissionColor", currentColor * 2.5f);

        lineMat = new Material(sprite != null ? sprite : lit);

        BuildHandRig();
    }

    private void BuildHandRig()
    {
        handRoot = new GameObject("SpectralQiHandRig");
        handRoot.transform.SetParent(transform, false);

        for (int i = 0; i < 21; i++)
        {
            GameObject j = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            j.name = $"QiJoint_{i}";
            j.transform.SetParent(handRoot.transform, false);
            bool isTip = (i == 4 || i == 8 || i == 12 || i == 16 || i == 20);
            j.transform.localScale = Vector3.one * (isTip ? 0.14f : 0.085f);
            if (j.TryGetComponent<Collider>(out Collider c)) Destroy(c);

            Renderer r = j.GetComponent<Renderer>();
            r.sharedMaterial = jointMat;
            joints[i] = j.transform;
            jointRenderers[i] = r;
        }

        chains = new LineRenderer[FingerChains.Length];
        for (int cIdx = 0; cIdx < FingerChains.Length; cIdx++)
        {
            GameObject cObj = new GameObject($"QiBoneChain_{cIdx}");
            cObj.transform.SetParent(handRoot.transform, false);
            LineRenderer lr = cObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = lineMat;
            lr.positionCount = FingerChains[cIdx].Length;
            lr.startWidth = 0.065f;
            lr.endWidth = 0.025f;
            lr.startColor = currentColor;
            lr.endColor = Color.white;
            chains[cIdx] = lr;
        }

        handRoot.SetActive(false);
    }

    public void UpdateHand(bool hasHand, Vector3 orbWorldPos, float[] landmarksFlat, Color elementColor)
    {
        isVisible = hasHand && landmarksFlat != null && landmarksFlat.Length >= 63;
        if (handRoot.activeSelf != isVisible)
        {
            handRoot.SetActive(isVisible);
        }
        if (!isVisible) return;

        currentColor = Color.Lerp(currentColor, elementColor, Time.deltaTime * 10f);

        // Anchor wrist slightly below/behind the orb so the palm cradles the Qi orb
        Vector3 wristAnchor = orbWorldPos + new Vector3(0f, -0.75f, -0.35f);

        for (int i = 0; i < 21; i++)
        {
            float lx = landmarksFlat[i * 3];
            float ly = -landmarksFlat[i * 3 + 1]; // Invert MediaPipe Y to Unity Y-up
            float lz = -landmarksFlat[i * 3 + 2];
            targetPositions[i] = wristAnchor + new Vector3(lx, ly, lz) * handScale;
        }
    }

    private void Update()
    {
        if (!isVisible) return;

        float lerpRate = Time.deltaTime * 24f;
        for (int i = 0; i < 21; i++)
        {
            joints[i].position = Vector3.Lerp(joints[i].position, targetPositions[i], lerpRate);

            bool isTip = (i == 4 || i == 8 || i == 12 || i == 16 || i == 20);
            jointRenderers[i].GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", isTip ? Color.white : currentColor);
            mpb.SetColor("_EmissionColor", currentColor * (isTip ? 3.5f : 2.0f));
            jointRenderers[i].SetPropertyBlock(mpb);
        }

        Color tipCol = Color.Lerp(currentColor, Color.white, 0.45f);
        for (int cIdx = 0; cIdx < FingerChains.Length; cIdx++)
        {
            int[] ids = FingerChains[cIdx];
            LineRenderer lr = chains[cIdx];
            lr.startColor = currentColor;
            lr.endColor = tipCol;
            for (int k = 0; k < ids.Length; k++)
            {
                lr.SetPosition(k, joints[ids[k]].position);
            }
        }
    }

    private void OnDestroy()
    {
        if (jointMat != null) Destroy(jointMat);
        if (lineMat != null) Destroy(lineMat);
    }
}
