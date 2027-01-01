using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Five Elements (Wuxing) + Celestial Donghua affinities.
/// </summary>
public enum WuxingElement
{
    Fire,       // Huo  - Crimson/Orange (Destruction, Fire Lotus)
    Water,      // Shui - Azure/Cyan (Shield, Barrier, Flow)
    Metal,      // Jin  - Silver/Violet-White (Sword Intent, Piercing)
    Wood,       // Mu   - Emerald/Jade (Heal, Vitality)
    Earth,      // Tu   - Amber/Ochre (Earthquake, Mountain)
    Lightning,  // Lei  - Heavenly Purple-Gold (Tribulation)
    GoldenDao   // Dao  - Imperial Gold (Aura, Grand Array, Dragon)
}

/// <summary>
/// Central cached material & AI-generated texture library for SymbiotixEngine.
/// Loads VFX textures from Assets/Resources/VFX/ and caches URP HLSL materials
/// to guarantee zero per-cast material allocations on Intel Iris Xe.
/// </summary>
public class SpellMaterialLibrary : MonoBehaviour
{
    public static SpellMaterialLibrary Instance { get; private set; }

    public Texture2D BaguaTex { get; private set; }
    public Texture2D LotusTex { get; private set; }
    public Texture2D InkImpactTex { get; private set; }
    public Texture2D QiNoiseTex { get; private set; }

    private Shader formationShader;
    private Shader additiveShader;
    private Shader dissolveShader;
    private Shader fresnelShader;

    private readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        BaguaTex = Resources.Load<Texture2D>("VFX/bagua_formation");
        LotusTex = Resources.Load<Texture2D>("VFX/lotus_array");
        InkImpactTex = Resources.Load<Texture2D>("VFX/ink_impact_burst");
        QiNoiseTex = Resources.Load<Texture2D>("VFX/qi_noise");

        formationShader = Shader.Find("Symbiotix/DonghuaFormation") ?? Shader.Find("Sprites/Default");
        additiveShader = Shader.Find("Symbiotix/DonghuaAdditiveGlow") ?? Shader.Find("Sprites/Default");
        dissolveShader = Shader.Find("Symbiotix/DonghuaEnergyDissolve") ?? Shader.Find("Sprites/Default");
        fresnelShader = Shader.Find("Symbiotix/DonghuaFresnelShield") ?? Shader.Find("Universal Render Pipeline/Lit");
    }

    public Material GetFormationMaterial(bool useLotus)
    {
        string key = useLotus ? "formation_lotus" : "formation_bagua";
        if (cache.TryGetValue(key, out Material m) && m != null) return m;

        m = new Material(formationShader);
        Texture2D tex = useLotus ? (LotusTex ?? BaguaTex) : (BaguaTex ?? LotusTex);
        if (tex != null) m.SetTexture("_MainTex", tex);
        if (QiNoiseTex != null) m.SetTexture("_NoiseTex", QiNoiseTex);
        m.SetFloat("_Intensity", 2.8f);
        cache[key] = m;
        return m;
    }

    public Material GetInkImpactMaterial()
    {
        if (cache.TryGetValue("ink_impact", out Material m) && m != null) return m;
        m = new Material(additiveShader);
        if (InkImpactTex != null) m.SetTexture("_MainTex", InkImpactTex);
        m.SetFloat("_Intensity", 3.2f);
        cache["ink_impact"] = m;
        return m;
    }

    public Material GetFresnelShieldMaterial()
    {
        if (cache.TryGetValue("fresnel_shield", out Material m) && m != null) return m;
        m = new Material(fresnelShader);
        if (BaguaTex != null) m.SetTexture("_MainTex", BaguaTex);
        m.SetFloat("_FresnelPower", 2.4f);
        m.SetFloat("_Intensity", 2.6f);
        cache["fresnel_shield"] = m;
        return m;
    }

    public Material GetDissolveMaterial()
    {
        if (cache.TryGetValue("dissolve", out Material m) && m != null) return m;
        m = new Material(dissolveShader);
        if (BaguaTex != null) m.SetTexture("_MainTex", BaguaTex);
        if (QiNoiseTex != null) m.SetTexture("_NoiseTex", QiNoiseTex);
        cache["dissolve"] = m;
        return m;
    }

    public static WuxingElement GetSpellElement(string spellName)
    {
        switch ((spellName ?? "").ToUpper())
        {
            case "FIREBALL": return WuxingElement.Fire;
            case "SHIELD":
            case "BARRIER": return WuxingElement.Water;
            case "ENERGY_SLASH": return WuxingElement.Metal;
            case "HEAL": return WuxingElement.Wood;
            case "EARTHQUAKE": return WuxingElement.Earth;
            case "LIGHTNING": return WuxingElement.Lightning;
            default: return WuxingElement.GoldenDao;
        }
    }

    public static Color GetElementColor(WuxingElement el)
    {
        switch (el)
        {
            case WuxingElement.Fire: return new Color(1.0f, 0.28f, 0.05f, 1f);
            case WuxingElement.Water: return new Color(0.15f, 0.85f, 1.0f, 1f);
            case WuxingElement.Metal: return new Color(0.82f, 0.72f, 1.0f, 1f);
            case WuxingElement.Wood: return new Color(0.20f, 1.0f, 0.48f, 1f);
            case WuxingElement.Earth: return new Color(0.95f, 0.62f, 0.18f, 1f);
            case WuxingElement.Lightning: return new Color(0.95f, 0.88f, 0.20f, 1f);
            default: return new Color(1.0f, 0.84f, 0.28f, 1f);
        }
    }

    /// <summary>
    /// Wuxing overcoming cycle multiplier: Water > Fire > Metal > Wood > Earth > Water.
    /// </summary>
    public static float GetWuxingMultiplier(WuxingElement attack, WuxingElement targetAffinity, out string reactionLabel)
    {
        reactionLabel = "";
        if ((attack == WuxingElement.Water && targetAffinity == WuxingElement.Fire) ||
            (attack == WuxingElement.Fire && targetAffinity == WuxingElement.Metal) ||
            (attack == WuxingElement.Metal && targetAffinity == WuxingElement.Wood) ||
            (attack == WuxingElement.Wood && targetAffinity == WuxingElement.Earth) ||
            (attack == WuxingElement.Earth && targetAffinity == WuxingElement.Water))
        {
            reactionLabel = "WUXING OVERCOME! 1.5x";
            return 1.5f;
        }
        if (attack == WuxingElement.Lightning || attack == WuxingElement.GoldenDao)
        {
            reactionLabel = "HEAVENLY DAO! 1.3x";
            return 1.3f;
        }
        return 1.0f;
    }

    private void OnDestroy()
    {
        foreach (var m in cache.Values)
        {
            if (m != null) Destroy(m);
        }
        cache.Clear();
    }
}
