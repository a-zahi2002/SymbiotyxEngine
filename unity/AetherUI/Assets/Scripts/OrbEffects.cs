using UnityEngine;

/// <summary>
/// Visual effects for the GestureOrb. Reacts to live hand coordinates, intensity,
/// Qi focus state, and cast spells from the SymbiotixEngine backend.
/// </summary>
public class OrbEffects : MonoBehaviour
{
    [Header("Zoom Settings")]
    public float zoomSpeed = 8f;
    public float baseScale = 1f;
    public float scaleMultiplier = 0.45f;

    [Header("Color Options")]
    public Color lowIntensityColor = new Color(0.2f, 0.4f, 1f, 1f);
    public Color highIntensityColor = new Color(1f, 0.2f, 0.4f, 1f);
    public float maxIntensityForColor = 3f;
    public float spellColorHoldDuration = 1.5f;

    [Header("Hand Tracking Mapping")]
    public float trackingSpeed = 12f;
    public float horizontalRange = 12f;
    public float verticalRange = 8f;
    public float depthRange = -6f;

    private SpellEffectsManager spellEffectsManager;
    private OrbRotator orbRotator;

    private Renderer[] orbRenderers;
    private MaterialPropertyBlock propertyBlock;
    private TrailRenderer trail;
    private ParticleSystem particles;

    private float targetIntensity = 0f;
    private float currentIntensity = 0f;

    private Vector3 startPosition;
    private Vector3 targetPosition;
    private Quaternion targetRotation;

    private string displayedSpell = "NONE";
    private float spellColorTimer = 0f;

    void Awake()
    {
        startPosition = transform.position;
        targetPosition = startPosition;
        targetRotation = transform.rotation;

        orbRenderers = GetComponentsInChildren<Renderer>();
        propertyBlock = new MaterialPropertyBlock();

        // Unity 6 API: FindFirstObjectByType (replaces deprecated FindObjectOfType)
        spellEffectsManager = FindFirstObjectByType<SpellEffectsManager>();
        if (spellEffectsManager == null)
        {
            spellEffectsManager = gameObject.AddComponent<SpellEffectsManager>();
        }

        orbRotator = GetComponent<OrbRotator>();

        // 1) Trail Renderer
        trail = GetComponent<TrailRenderer>();
        if (trail == null)
        {
            trail = gameObject.AddComponent<TrailRenderer>();
            trail.startWidth = 0.45f;
            trail.endWidth = 0f;
            trail.time = 0.45f;
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                trail.material = new Material(spriteShader);
            }
        }

        // 2) Particle System (lightweight burst only)
        particles = GetComponent<ParticleSystem>();
        if (particles == null)
        {
            GameObject psObj = new GameObject("OrbParticles");
            psObj.transform.SetParent(this.transform, false);
            particles = psObj.AddComponent<ParticleSystem>();

            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 80;
            main.startSpeed = 5f;
            main.startSize = 0.25f;
            main.startLifetime = 0.8f;

            var emission = particles.emission;
            emission.rateOverTime = 0;
        }
    }

    void Update()
    {
        if (spellColorTimer > 0f)
        {
            spellColorTimer -= Time.deltaTime;
            if (spellColorTimer <= 0f)
            {
                displayedSpell = "NONE";
            }
        }

        currentIntensity = Mathf.Lerp(currentIntensity, targetIntensity, Time.deltaTime * zoomSpeed);

        float moveSpeed = (displayedSpell != "NONE") ? zoomSpeed : trackingSpeed;
        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * moveSpeed);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * zoomSpeed);

        // 1. Scale
        float targetScale = baseScale + (currentIntensity * scaleMultiplier);
        transform.localScale = Vector3.one * targetScale;

        // 2. Color & HDR Emission via MaterialPropertyBlock (zero material allocation)
        Color targetColor = GetSpellColor(displayedSpell, currentIntensity);

        if (orbRenderers != null)
        {
            foreach (Renderer rnd in orbRenderers)
            {
                if (rnd == null || rnd == trail) continue;
                rnd.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor("_BaseColor", targetColor);
                propertyBlock.SetColor("_Color", targetColor);
                propertyBlock.SetColor("_EmissionColor", targetColor * (1f + currentIntensity));
                rnd.SetPropertyBlock(propertyBlock);
            }
        }

        // 3. Trail
        if (trail != null)
        {
            trail.startColor = targetColor;
            trail.endColor = new Color(targetColor.r, targetColor.g, targetColor.b, 0f);
            trail.startWidth = 0.4f + (currentIntensity * 0.18f);
        }
    }

    public void HandleGesture(string command, float intensity)
    {
        HandleGesture(new GestureCommand { command = command, intensity = intensity, spell = "NONE" });
    }

    public void HandleGesture(GestureCommand cmd)
    {
        if (cmd == null) return;
        string command = string.IsNullOrEmpty(cmd.command) ? "idle" : cmd.command;
        float intensity = cmd.intensity;

        if (orbRotator != null && command != "idle")
        {
            orbRotator.NotifyCommandReceived();
        }

        if (command == "idle")
        {
            targetPosition = startPosition;
            targetIntensity = 0f;
            if (spellColorTimer <= 0f) displayedSpell = "NONE";
            return;
        }

        targetIntensity = intensity;

        // Persist cast spell color for spellColorHoldDuration instead of resetting on next tracking packet
        if (!string.IsNullOrEmpty(cmd.spell) && cmd.spell != "NONE")
        {
            displayedSpell = cmd.spell;
            spellColorTimer = spellColorHoldDuration;
        }
        else if (spellColorTimer <= 0f && !string.IsNullOrEmpty(cmd.active_spell) && cmd.active_spell != "NONE")
        {
            displayedSpell = cmd.active_spell;
        }

        string cmdLower = command.ToLower();

        if (cmd.has_hand)
        {
            float tx = (cmd.hand_x - 0.5f) * horizontalRange;
            float ty = (0.5f - cmd.hand_y) * verticalRange;
            float tz = cmd.hand_z * depthRange;
            targetPosition = startPosition + new Vector3(tx, ty, tz);

            if (cmdLower == "rotate_cw")
            {
                targetRotation *= Quaternion.Euler(0f, intensity * 45f, 0f);
            }
            else if (cmdLower == "rotate_ccw")
            {
                targetRotation *= Quaternion.Euler(0f, -intensity * 45f, 0f);
            }
            else if (cmdLower == "zoom_in")
            {
                targetIntensity = intensity * 1.4f;
            }
            else if (cmdLower == "zoom_out")
            {
                targetIntensity = intensity * 0.6f;
            }
        }
        else
        {
            switch (cmdLower)
            {
                case "swipe_left":
                    targetPosition = startPosition + (Vector3.left * intensity * 2f);
                    break;
                case "swipe_right":
                    targetPosition = startPosition + (Vector3.right * intensity * 2f);
                    break;
                case "rotate_cw":
                    targetRotation *= Quaternion.Euler(0f, intensity * 45f, 0f);
                    break;
                case "rotate_ccw":
                    targetRotation *= Quaternion.Euler(0f, -intensity * 45f, 0f);
                    break;
                case "zoom_in":
                    targetIntensity = intensity * 1.5f;
                    targetPosition = startPosition + (Vector3.back * intensity * 1f);
                    break;
                case "zoom_out":
                    targetIntensity = intensity * 0.5f;
                    targetPosition = startPosition + (Vector3.forward * intensity * 1f);
                    break;
                case "barrier":
                    targetIntensity = intensity * 2.0f;
                    targetPosition = startPosition;
                    break;
                case "swipe_up":
                    targetPosition = startPosition + (Vector3.up * intensity * 2f);
                    break;
                case "swipe_down":
                    targetPosition = startPosition + (Vector3.down * intensity * 2f);
                    break;
            }
        }

        Color activeElemColor = GetSpellColor(displayedSpell, intensity);

        // Update Spectral Qi Hand avatar (21 smoothed landmarks cradling the orb)
        if (SpectralQiHand.Instance != null)
        {
            SpectralQiHand.Instance.UpdateHand(cmd.has_hand, transform.position, cmd.landmarks_flat, activeElemColor);
        }

        // Subtle camera FOV push-in while charging Qi
        if (CinematicCameraDirector.Instance != null)
        {
            bool charging = cmd.state == "PREPARING" || cmd.state == "GATHERING_QI" || cmd.state == "CHARGING";
            CinematicCameraDirector.Instance.SetChargingFocus(charging, cmd.qi_level / 40f);
        }

        // Update live Qi-charging Daoist/Bagua Magic Array around the orb
        if (MagicArrayRenderer.Instance != null)
        {
            string arraySpell = !string.IsNullOrEmpty(cmd.active_spell) && cmd.active_spell != "NONE"
                ? cmd.active_spell
                : displayedSpell;
            MagicArrayRenderer.Instance.UpdateQiState(
                cmd.state ?? "IDLE",
                arraySpell,
                cmd.qi_level,
                transform.position,
                GetSpellColor(arraySpell, intensity)
            );
        }

        // Flash recognized 3D geometric rune glyph
        if (RuneBrush3D.Instance != null && !string.IsNullOrEmpty(cmd.rune) && cmd.rune != "NONE" && !string.IsNullOrEmpty(cmd.spell) && cmd.spell != "NONE")
        {
            RuneBrush3D.Instance.FlashRecognizedRune(cmd.rune, transform.position, GetSpellColor(cmd.spell, intensity));
        }

        // Trigger full 4-Phase Choreographed Donghua Spell VFX (Anticipation -> Release -> Impact -> Aftermath)
        if (!string.IsNullOrEmpty(cmd.spell) && cmd.spell != "NONE")
        {
            if (SpellChoreographer.Instance != null)
            {
                SpellChoreographer.Instance.CastChoreographedSpell(cmd.spell, transform.position, intensity);
            }
            else if (spellEffectsManager != null)
            {
                spellEffectsManager.CastSpell(cmd.spell, transform.position, intensity);
            }
        }

        // Secondary particle burst on high-intensity cast
        if (command != "tracking" && intensity > 1.2f && particles != null)
        {
            var main = particles.main;
            main.startColor = GetSpellColor(displayedSpell, intensity);
            particles.Emit(Mathf.Min(30, (int)(intensity * 10)));
        }
    }

    private Color GetSpellColor(string spell, float intensity)
    {
        if (string.IsNullOrEmpty(spell) || spell == "NONE")
        {
            float t = Mathf.Clamp01(intensity / maxIntensityForColor);
            return Color.Lerp(lowIntensityColor, highIntensityColor, t);
        }

        switch (spell.ToUpper())
        {
            case "FIREBALL": return new Color(1f, 0.3f, 0f, 1f);
            case "SHIELD":
            case "BARRIER": return new Color(0.2f, 0.8f, 1f, 1f);
            case "ENERGY_SLASH": return new Color(0.7f, 0f, 1f, 1f);
            case "HEAL": return new Color(0.2f, 1f, 0.4f, 1f);
            case "LIGHTNING": return new Color(1f, 0.9f, 0f, 1f);
            case "AURA": return new Color(1f, 0.84f, 0f, 1f);
            case "DRAGON_SUMMON": return new Color(1f, 0.2f, 0.6f, 1f);
            case "MAGIC_FORMATION": return new Color(0.5f, 0f, 0.5f, 1f);
            case "EARTHQUAKE": return new Color(0.6f, 0.4f, 0.2f, 1f);
            default:
                float tDef = Mathf.Clamp01(intensity / maxIntensityForColor);
                return Color.Lerp(lowIntensityColor, highIntensityColor, tDef);
        }
    }
}
