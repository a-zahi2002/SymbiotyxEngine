using UnityEngine;

/// <summary>
/// Manages Cultivation Realm progression (Qi Condensation -> Foundation -> Golden Core ->
/// Nascent Soul -> Spirit Severing -> Immortal Dao) and Spirit Core Wuxing elemental weakness.
/// </summary>
public class CultivationRealmManager : MonoBehaviour
{
    public static CultivationRealmManager Instance { get; private set; }

    private static readonly string[] RealmNames = new[]
    {
        "Qi Condensation",
        "Foundation Establishment",
        "Golden Core",
        "Nascent Soul",
        "Spirit Severing",
        "Immortal Dao"
    };

    private static readonly float[] RealmThresholds = new[]
    {
        0f, 100f, 260f, 520f, 900f, 1500f
    };

    private static readonly WuxingElement[] CoreCycle = new[]
    {
        WuxingElement.Metal,
        WuxingElement.Wood,
        WuxingElement.Water,
        WuxingElement.Fire,
        WuxingElement.Earth
    };

    public int RealmIndex { get; private set; } = 0;
    public float QiXP { get; private set; } = 0f;
    public WuxingElement CoreAffinity { get; private set; } = WuxingElement.Metal;
    public string LastReactionBanner { get; private set; } = "";
    public float BannerTimer { get; private set; } = 0f;

    private int hitsOnCurrentElement = 0;

    public string CurrentRealmName => RealmNames[Mathf.Clamp(RealmIndex, 0, RealmNames.Length - 1)];

    public float NextRealmProgress
    {
        get
        {
            if (RealmIndex >= RealmThresholds.Length - 1) return 1f;
            float curr = RealmThresholds[RealmIndex];
            float next = RealmThresholds[RealmIndex + 1];
            return Mathf.Clamp01((QiXP - curr) / Mathf.Max(1f, next - curr));
        }
    }

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
    }

    public void AwardCastXP(string spellName, WuxingElement attackElement, float intensity)
    {
        float mult = SpellMaterialLibrary.GetWuxingMultiplier(attackElement, CoreAffinity, out string reaction);
        float gained = (24f + intensity * 12f) * mult;
        QiXP += gained;

        if (!string.IsNullOrEmpty(reaction))
        {
            LastReactionBanner = $"{reaction}  (+{gained:0} Qi XP)";
            BannerTimer = 2.2f;
        }

        // Shift Spirit Core elemental affinity every 3 casts
        hitsOnCurrentElement++;
        if (hitsOnCurrentElement >= 3)
        {
            hitsOnCurrentElement = 0;
            int nextIdx = (System.Array.IndexOf(CoreCycle, CoreAffinity) + 1) % CoreCycle.Length;
            CoreAffinity = CoreCycle[nextIdx];
        }

        // Check for Cultivation Realm Breakthrough!
        while (RealmIndex < RealmThresholds.Length - 1 && QiXP >= RealmThresholds[RealmIndex + 1])
        {
            RealmIndex++;
            TriggerBreakthroughCinematic();
        }
    }

    private void TriggerBreakthroughCinematic()
    {
        LastReactionBanner = $"REALM BREAKTHROUGH: {CurrentRealmName.ToUpper()}!";
        BannerTimer = 4.0f;
        Debug.Log($"[CultivationRealm] BREAKTHROUGH -> {CurrentRealmName}!");

        if (DonghuaPostFX.Instance != null)
        {
            DonghuaPostFX.Instance.TriggerBreakthroughFlash();
        }
        if (CinematicCameraDirector.Instance != null)
        {
            CinematicCameraDirector.Instance.AddTrauma(0.85f);
        }
        if (CultivationArenaBuilder.Instance != null)
        {
            CultivationArenaBuilder.Instance.PulseArena(new Color(1f, 0.86f, 0.28f, 1f));
        }
        if (MagicArrayRenderer.Instance != null)
        {
            MagicArrayRenderer.Instance.SpawnTransientArray(
                new Vector3(0f, -2.0f, 2.5f),
                Quaternion.Euler(90f, 0f, 0f),
                new Color(1f, 0.86f, 0.28f, 1f),
                7.2f,
                3.5f
            );
        }
    }

    private void Update()
    {
        if (BannerTimer > 0f)
        {
            BannerTimer = Mathf.Max(0f, BannerTimer - Time.unscaledDeltaTime);
        }
    }
}
