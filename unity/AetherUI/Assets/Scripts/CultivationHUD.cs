using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Lightweight, zero-asset runtime HUD + Spell Grimoire overlay for SymbiotixEngine AetherUI.
/// Press [H] to toggle HUD, [G] to toggle the Cultivation Spell Grimoire.
/// </summary>
public class CultivationHUD : MonoBehaviour
{
    public bool showHUD = true;
    public bool showGrimoire = true;

    private CommandReceiver receiver;
    private string currentMudra = "UNKNOWN";
    private string currentState = "IDLE";
    private string activeSpell = "NONE";
    private string lastCastSpell = "NONE";
    private string activeRune = "NONE";
    private bool isDrawing = false;
    private float qiLevel = 0f;
    private float intensity = 0f;
    private float fps = 60f;

    private GUIStyle panelStyle;
    private GUIStyle titleStyle;
    private GUIStyle headerStyle;
    private GUIStyle labelStyle;
    private GUIStyle smallStyle;
    private GUIStyle barBgStyle;
    private GUIStyle barFillStyle;
    private Texture2D darkTex;
    private Texture2D barBgTex;
    private Texture2D barFillTex;
    private bool stylesInitialized = false;

    public void BindReceiver(CommandReceiver r)
    {
        receiver = r;
    }

    public void UpdateState(GestureCommand cmd)
    {
        if (cmd == null) return;
        if (!string.IsNullOrEmpty(cmd.gesture)) currentMudra = cmd.gesture;
        if (!string.IsNullOrEmpty(cmd.state)) currentState = cmd.state;
        if (!string.IsNullOrEmpty(cmd.active_spell)) activeSpell = cmd.active_spell;
        if (!string.IsNullOrEmpty(cmd.rune)) activeRune = cmd.rune;
        if (!string.IsNullOrEmpty(cmd.spell) && cmd.spell != "NONE") lastCastSpell = cmd.spell;
        isDrawing = cmd.is_drawing;
        qiLevel = cmd.qi_level;
        intensity = cmd.intensity;
    }

    private void Update()
    {
        if (Time.unscaledDeltaTime > 0f)
        {
            fps = Mathf.Lerp(fps, 1f / Time.unscaledDeltaTime, 0.1f);
        }

        bool toggleHud = false;
        bool toggleGrimoire = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.hKey.wasPressedThisFrame) toggleHud = true;
            if (Keyboard.current.gKey.wasPressedThisFrame) toggleGrimoire = true;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.H)) toggleHud = true;
        if (Input.GetKeyDown(KeyCode.G)) toggleGrimoire = true;
#endif
        if (toggleHud) showHUD = !showHUD;
        if (toggleGrimoire) showGrimoire = !showGrimoire;
    }

    private void InitStyles()
    {
        if (stylesInitialized) return;

        darkTex = MakeTex(new Color(0.05f, 0.06f, 0.12f, 0.80f));
        barBgTex = MakeTex(new Color(0.16f, 0.18f, 0.28f, 0.92f));
        barFillTex = MakeTex(new Color(0.22f, 0.88f, 0.78f, 0.95f));

        panelStyle = new GUIStyle(GUI.skin.box);
        panelStyle.normal.background = darkTex;
        panelStyle.padding = new RectOffset(12, 12, 10, 10);

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = 15;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = new Color(1f, 0.84f, 0.30f, 1f);

        headerStyle = new GUIStyle(GUI.skin.label);
        headerStyle.fontSize = 12;
        headerStyle.fontStyle = FontStyle.Bold;
        headerStyle.normal.textColor = new Color(0.35f, 0.92f, 1f, 1f);

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = 13;
        labelStyle.normal.textColor = Color.white;

        smallStyle = new GUIStyle(GUI.skin.label);
        smallStyle.fontSize = 11;
        smallStyle.normal.textColor = new Color(0.86f, 0.88f, 0.95f, 1f);

        barBgStyle = new GUIStyle(GUI.skin.box);
        barBgStyle.normal.background = barBgTex;

        barFillStyle = new GUIStyle(GUI.skin.box);
        barFillStyle.normal.background = barFillTex;

        stylesInitialized = true;
    }

    private static Texture2D MakeTex(Color col)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, col);
        tex.Apply();
        return tex;
    }

    private void OnDestroy()
    {
        if (darkTex != null) Destroy(darkTex);
        if (barBgTex != null) Destroy(barBgTex);
        if (barFillTex != null) Destroy(barFillTex);
    }

    private void OnGUI()
    {
        InitStyles();

        if (showHUD)
        {
            DrawStatusPanel();
        }
        if (showGrimoire)
        {
            DrawGrimoirePanel();
        }
        DrawReactionBanner();
    }

    private void DrawReactionBanner()
    {
        if (CultivationRealmManager.Instance == null || CultivationRealmManager.Instance.BannerTimer <= 0f) return;
        string banner = CultivationRealmManager.Instance.LastReactionBanner;
        if (string.IsNullOrEmpty(banner)) return;

        float bw = 460f;
        float bh = 46f;
        Rect r = new Rect((Screen.width - bw) * 0.5f, 22f, bw, bh);
        GUI.Box(r, GUIContent.none, panelStyle);

        GUIStyle centered = new GUIStyle(titleStyle);
        centered.alignment = TextAnchor.MiddleCenter;
        centered.fontSize = 17;
        GUI.Label(r, banner, centered);
    }

    private void DrawStatusPanel()
    {
        bool connected = receiver != null && receiver.IsConnected;
        int hits = (CultivationArenaBuilder.Instance != null && CultivationArenaBuilder.Instance.SpiritCore != null)
            ? CultivationArenaBuilder.Instance.SpiritCore.TotalHits
            : 0;
        string realm = CultivationRealmManager.Instance != null ? CultivationRealmManager.Instance.CurrentRealmName : "Qi Condensation";
        string coreEl = CultivationRealmManager.Instance != null ? CultivationRealmManager.Instance.CoreAffinity.ToString() : "Metal";
        float realmProg = CultivationRealmManager.Instance != null ? CultivationRealmManager.Instance.NextRealmProgress : 0f;

        Rect panelRect = new Rect(16, 16, 318, 272);
        GUI.Box(panelRect, GUIContent.none, panelStyle);

        GUILayout.BeginArea(new Rect(panelRect.x + 12, panelRect.y + 8, panelRect.width - 24, panelRect.height - 16));
        GUILayout.Label("SYMBIOTIX  |  DONGHUA ARENA", titleStyle);

        Color prev = GUI.color;
        GUI.color = connected ? new Color(0.3f, 1f, 0.5f) : new Color(1f, 0.65f, 0.2f);
        GUILayout.Label($"Status: {(connected ? "CONNECTED" : "WAITING FOR BACKEND...")}   ({fps:0} FPS)", labelStyle);
        GUI.color = prev;

        GUILayout.Label($"Realm : {realm}", headerStyle);
        Rect xpBar = GUILayoutUtility.GetRect(275, 8);
        GUI.Box(xpBar, GUIContent.none, barBgStyle);
        if (realmProg > 0.01f)
        {
            GUI.Box(new Rect(xpBar.x, xpBar.y, xpBar.width * realmProg, xpBar.height), GUIContent.none, barFillStyle);
        }

        GUILayout.Label($"Core Affinity: {coreEl}   |   Hits: {hits}", labelStyle);
        GUILayout.Label($"Mudra : {currentMudra}" + (isDrawing ? "  [DRAWING SEAL]" : ""), labelStyle);
        GUILayout.Label($"State : {currentState}   |   Rune: {activeRune}", labelStyle);
        GUILayout.Label($"Focus : {activeSpell}   |   Cast: {lastCastSpell}", labelStyle);
        GUILayout.Label($"Qi    : {qiLevel:0.0}   |   Intensity: {intensity:0.00}", labelStyle);

        GUILayout.Space(4);
        Rect barRect = GUILayoutUtility.GetRect(275, 11);
        GUI.Box(barRect, GUIContent.none, barBgStyle);
        float fillFrac = Mathf.Clamp01(qiLevel / 40f);
        if (fillFrac > 0.01f)
        {
            GUI.Box(new Rect(barRect.x, barRect.y, barRect.width * fillFrac, barRect.height), GUIContent.none, barFillStyle);
        }

        GUILayout.Space(4);
        GUILayout.Label("[H] Hide HUD   |   [G] Toggle Grimoire", smallStyle);
        GUILayout.EndArea();
    }

    private void DrawGrimoirePanel()
    {
        float w = 315f;
        float h = 365f;
        Rect rect = new Rect(Screen.width - w - 16f, 16f, w, h);
        GUI.Box(rect, GUIContent.none, panelStyle);

        GUILayout.BeginArea(new Rect(rect.x + 12, rect.y + 8, rect.width - 24, rect.height - 16));
        GUILayout.Label("CULTIVATION SPELL GRIMOIRE", titleStyle);

        GUILayout.Label("1. AIR-DRAWN SEALS (Point / Pinch)", headerStyle);
        GUILayout.Label("  Circle   -> Fire Lotus (FIREBALL)", smallStyle);
        GUILayout.Label("  Triangle -> Azure Bagua Shield", smallStyle);
        GUILayout.Label("  Star     -> Nine-Heavens Lightning", smallStyle);
        GUILayout.Label("  Square   -> Grand Sealing Array", smallStyle);
        GUILayout.Label("  Spiral   -> Azure Spirit Dragon", smallStyle);
        GUILayout.Label("  Z-Seal   -> Flying Sword Qi Slash", smallStyle);

        GUILayout.Space(4);
        GUILayout.Label("2. MID-AIR MOTIONS (No need to hide hand)", headerStyle);
        GUILayout.Label("  Swipe L/R -> Shield / Sword Slash", smallStyle);
        GUILayout.Label("  Swipe U/D -> Earthquake / Lightning", smallStyle);
        GUILayout.Label("  Rotate CW -> Emperor Golden Aura", smallStyle);
        GUILayout.Label("  Zoom In/Out -> Jade Heal / Dragon", smallStyle);

        GUILayout.Space(4);
        GUILayout.Label("3. DUAL-HAND & COMBO ARTS", headerStyle);
        GUILayout.Label("  2x Palm / 2x Fist -> Barrier / Quake", smallStyle);
        GUILayout.Label("  Fist -> Palm -> Pinch : Fireball", smallStyle);
        GUILayout.Label("  Lotus -> Tiger Seal   : Jade Heal", smallStyle);
        GUILayout.EndArea();
    }
}
