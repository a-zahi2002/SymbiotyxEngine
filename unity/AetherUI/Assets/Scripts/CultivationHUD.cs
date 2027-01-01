using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Lightweight, zero-asset runtime HUD overlay for SymbiotixEngine AetherUI.
/// Displays connection state, current mudra, Qi energy bar, active/cast spell, and FPS.
/// Press [H] to toggle HUD visibility.
/// </summary>
public class CultivationHUD : MonoBehaviour
{
    public bool showHUD = true;

    private CommandReceiver receiver;
    private string currentMudra = "UNKNOWN";
    private string currentState = "IDLE";
    private string activeSpell = "NONE";
    private string lastCastSpell = "NONE";
    private string activeRune = "NONE";
    private float qiLevel = 0f;
    private float intensity = 0f;
    private float fps = 60f;

    private GUIStyle panelStyle;
    private GUIStyle titleStyle;
    private GUIStyle labelStyle;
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
        qiLevel = cmd.qi_level;
        intensity = cmd.intensity;
    }

    private void Update()
    {
        if (Time.unscaledDeltaTime > 0f)
        {
            fps = Mathf.Lerp(fps, 1f / Time.unscaledDeltaTime, 0.1f);
        }

        bool togglePressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
        {
            togglePressed = true;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.H))
        {
            togglePressed = true;
        }
#endif
        if (togglePressed)
        {
            showHUD = !showHUD;
        }
    }

    private void InitStyles()
    {
        if (stylesInitialized) return;

        darkTex = MakeTex(new Color(0.06f, 0.07f, 0.12f, 0.78f));
        barBgTex = MakeTex(new Color(0.18f, 0.20f, 0.28f, 0.9f));
        barFillTex = MakeTex(new Color(0.20f, 0.85f, 0.75f, 0.95f));

        panelStyle = new GUIStyle(GUI.skin.box);
        panelStyle.normal.background = darkTex;
        panelStyle.padding = new RectOffset(12, 12, 10, 10);

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = 15;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = new Color(1f, 0.84f, 0.3f, 1f);

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = 13;
        labelStyle.normal.textColor = Color.white;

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
        if (!showHUD) return;
        InitStyles();

        bool connected = receiver != null && receiver.IsConnected;
        Rect panelRect = new Rect(16, 16, 290, 198);
        GUI.Box(panelRect, GUIContent.none, panelStyle);

        GUILayout.BeginArea(new Rect(panelRect.x + 12, panelRect.y + 8, panelRect.width - 24, panelRect.height - 16));
        GUILayout.Label("SYMBIOTIX ENGINE  |  AetherUI", titleStyle);

        Color prevColor = GUI.color;
        GUI.color = connected ? new Color(0.3f, 1f, 0.5f) : new Color(1f, 0.65f, 0.2f);
        GUILayout.Label($"Status: {(connected ? "CONNECTED" : "WAITING FOR BACKEND...")}   ({fps:0} FPS)", labelStyle);
        GUI.color = prevColor;

        GUILayout.Label($"Mudra : {currentMudra}", labelStyle);
        GUILayout.Label($"State : {currentState}   |   Rune: {activeRune}", labelStyle);
        GUILayout.Label($"Focus : {activeSpell}   |   Last Cast: {lastCastSpell}", labelStyle);
        GUILayout.Label($"Qi    : {qiLevel:0.0}   |   Intensity: {intensity:0.00}", labelStyle);

        // Qi Progress Bar
        GUILayout.Space(4);
        Rect barRect = GUILayoutUtility.GetRect(250, 12);
        GUI.Box(barRect, GUIContent.none, barBgStyle);
        float fillFrac = Mathf.Clamp01(qiLevel / 40f);
        if (fillFrac > 0.01f)
        {
            GUI.Box(new Rect(barRect.x, barRect.y, barRect.width * fillFrac, barRect.height), GUIContent.none, barFillStyle);
        }

        GUILayout.Label("Press [H] to hide HUD", labelStyle);
        GUILayout.EndArea();
    }
}
