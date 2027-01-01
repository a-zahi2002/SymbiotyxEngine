using UnityEngine;
using NativeWebSocket;
using System;

/// <summary>
/// Represents a real-time command payload sent from the Python backend to Unity.
/// </summary>
[Serializable]
public class GestureCommand
{
    public string command;
    public float intensity;
    public string gesture;
    public string dynamic_gesture;
    public string rune;
    public string spell;
    public string active_spell;
    public string state;
    public float qi_level;
    public float velocity;
    public float confidence;
    public float hand_x;
    public float hand_y;
    public float hand_z;
    public bool has_hand;
    public bool is_drawing;
    public float draw_x;
    public float draw_y;
    public float rune_progress;
    public float[] landmarks_flat;
}

/// <summary>
/// Receives commands from the backend WebSocket server and forwards them to OrbEffects
/// and CultivationHUD. Optimized with 60 FPS frame pacing for shared-TDP laptop GPUs.
/// </summary>
public class CommandReceiver : MonoBehaviour
{
    private WebSocket websocket;

    [Header("Orb Settings")]
    [Tooltip("Drag your GestureOrb here, or leave empty to auto-find by name 'GestureOrb'.")]
    public GameObject gestureOrb;

    private OrbEffects orbEffects;
    private CultivationHUD hud;

    [Header("Connection Settings")]
    [Tooltip("Backend WebSocket URL. Default: ws://localhost:8000/ws")]
    public string backendUrl = "ws://localhost:8000/ws";

    [Tooltip("Seconds between reconnection attempts if connection fails.")]
    public float reconnectDelay = 3f;

    [Header("Performance (Laptop iGPU Frame Pacing)")]
    [Tooltip("Caps Unity frame rate so integrated GPUs (e.g. Intel Iris Xe) do not starve Python CV.")]
    public int targetFrameRate = 60;

    public bool IsConnected { get; private set; } = false;
    public GestureCommand LastCommand { get; private set; }

    private bool isConnecting = false;

    void Awake()
    {
        // Keep networking active when the Python camera window has focus
        Application.runInBackground = true;

        // Cap frame rate to preserve shared CPU+iGPU thermal headroom
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFrameRate;

        FindAndSetupOrb();
        SetupDonghuaSystems();
        SetupHUD();
    }

    private void SetupDonghuaSystems()
    {
        if (FindFirstObjectByType<CultivationArenaBuilder>() == null)
        {
            GameObject arenaObj = new GameObject("DonghuaCultivationArena");
            arenaObj.AddComponent<CultivationArenaBuilder>();
        }
        if (FindFirstObjectByType<MagicArrayRenderer>() == null)
        {
            GameObject arrObj = new GameObject("MagicArraySystem");
            arrObj.AddComponent<MagicArrayRenderer>();
        }
        if (FindFirstObjectByType<RuneBrush3D>() == null)
        {
            GameObject brushObj = new GameObject("RuneBrushSystem");
            brushObj.AddComponent<RuneBrush3D>();
        }
        if (FindFirstObjectByType<SpellMaterialLibrary>() == null)
        {
            GameObject libObj = new GameObject("SpellMaterialLibrary");
            libObj.AddComponent<SpellMaterialLibrary>();
        }
        if (FindFirstObjectByType<DonghuaPostFX>() == null)
        {
            GameObject fxObj = new GameObject("DonghuaPostFX");
            fxObj.AddComponent<DonghuaPostFX>();
        }
        if (FindFirstObjectByType<CinematicCameraDirector>() == null)
        {
            GameObject camDirObj = new GameObject("CinematicCameraDirector");
            camDirObj.AddComponent<CinematicCameraDirector>();
        }
        if (FindFirstObjectByType<SpellChoreographer>() == null)
        {
            GameObject chorObj = new GameObject("SpellChoreographer");
            chorObj.AddComponent<SpellChoreographer>();
        }
        if (FindFirstObjectByType<SpectralQiHand>() == null)
        {
            GameObject handObj = new GameObject("SpectralQiHand");
            handObj.AddComponent<SpectralQiHand>();
        }
        if (FindFirstObjectByType<CultivationRealmManager>() == null)
        {
            GameObject realmObj = new GameObject("CultivationRealmManager");
            realmObj.AddComponent<CultivationRealmManager>();
        }
    }

    private void SetupHUD()
    {
        hud = FindFirstObjectByType<CultivationHUD>();
        if (hud == null)
        {
            hud = gameObject.AddComponent<CultivationHUD>();
        }
        hud.BindReceiver(this);
    }

    private void FindAndSetupOrb()
    {
        if (gestureOrb == null)
        {
            gestureOrb = GameObject.Find("GestureOrb");
            if (gestureOrb == null)
            {
                Debug.LogError("[CommandReceiver] GestureOrb not found in scene!");
                return;
            }
        }

        orbEffects = gestureOrb.GetComponent<OrbEffects>();
        if (orbEffects == null)
        {
            orbEffects = gestureOrb.AddComponent<OrbEffects>();
        }
    }

    async void Start()
    {
        if (gestureOrb == null)
        {
            Debug.LogError("[CommandReceiver] Cannot start WebSocket — GestureOrb is missing.");
            return;
        }

        await ConnectWebSocket();
    }

    private async System.Threading.Tasks.Task ConnectWebSocket()
    {
        if (isConnecting) return;
        isConnecting = true;

        Debug.Log("[CommandReceiver] Connecting to " + backendUrl + " ...");
        websocket = new WebSocket(backendUrl);

        websocket.OnOpen += () =>
        {
            if (this == null) return;
            Debug.Log("[CommandReceiver] Connected to backend at " + backendUrl);
            IsConnected = true;
            isConnecting = false;
        };

        websocket.OnError += (e) =>
        {
            if (this == null) return;
            Debug.LogWarning("[CommandReceiver] WebSocket Error: " + e);
            IsConnected = false;
            isConnecting = false;
        };

        websocket.OnClose += (e) =>
        {
            if (this == null) return;
            Debug.LogWarning("[CommandReceiver] Connection closed. Reconnecting in " + reconnectDelay + "s");
            IsConnected = false;
            isConnecting = false;
            CancelInvoke(nameof(TryReconnect));
            Invoke(nameof(TryReconnect), reconnectDelay);
        };

        websocket.OnMessage += (bytes) =>
        {
            if (this == null) return;
            var message = System.Text.Encoding.UTF8.GetString(bytes);
            try
            {
                GestureCommand cmd = JsonUtility.FromJson<GestureCommand>(message);
                HandleCommand(cmd);
            }
            catch (Exception ex)
            {
                Debug.LogError("[CommandReceiver] Failed to parse command: " + ex.Message);
            }
        };

        try
        {
            await websocket.Connect();
        }
        catch (Exception ex)
        {
            if (this == null) return;
            Debug.LogWarning("[CommandReceiver] Failed to connect: " + ex.Message);
            IsConnected = false;
            isConnecting = false;
            CancelInvoke(nameof(TryReconnect));
            Invoke(nameof(TryReconnect), reconnectDelay);
        }
    }

    private async void TryReconnect()
    {
        if (this == null || IsConnected) return;
        await ConnectWebSocket();
    }

    void HandleCommand(GestureCommand cmd)
    {
        if (cmd == null || gestureOrb == null) return;

        LastCommand = cmd;

        if (RuneBrush3D.Instance != null)
        {
            RuneBrush3D.Instance.UpdateBrush(cmd.is_drawing, cmd.draw_x, cmd.draw_y);
        }
        if (orbEffects != null)
        {
            orbEffects.HandleGesture(cmd);
        }
        if (hud != null)
        {
            hud.UpdateState(cmd);
        }
    }

    void Update()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        websocket?.DispatchMessageQueue();
#endif
    }

    private async void OnApplicationQuit()
    {
        IsConnected = false;
        if (websocket != null && websocket.State == WebSocketState.Open)
        {
            await websocket.Close();
        }
    }

    [ContextMenu("Test Cast Fireball")]
    private void TestCastFireball()
    {
        HandleCommand(new GestureCommand
        {
            command = "fireball",
            intensity = 2.0f,
            gesture = "OPEN_PALM",
            spell = "FIREBALL",
            active_spell = "FIREBALL",
            state = "CASTING",
            qi_level = 20f,
            has_hand = false
        });
    }
}
