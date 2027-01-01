# AetherUI: Visual Feedback Implementation (Unity 6 URP)

## Overview
AetherUI (`unity/AetherUI`) is the Unity 6 (`6000.5.0f1`, URP 17.5) 3D frontend for SymbiotixEngine. `Assets/Scenes/MainScene.unity` is configured as the primary build scene.

## Key Scripts
- **`CommandReceiver.cs`**: Connects to `ws://localhost:8000/ws` via NativeWebSocket, enforces `Application.runInBackground = true`, caps frame rate to `60 FPS` for laptop integrated GPUs (e.g., Intel Iris Xe), and binds `GestureOrb` + `CultivationHUD`.
- **`OrbEffects.cs`**:
  - Tracks live hand coordinates smoothly (`Vector3.Lerp`) and scales with intensity.
  - Uses `MaterialPropertyBlock` for zero-allocation HDR emission and color updates.
  - Persists cast spell colors for `1.5s` (`spellColorHoldDuration`) and previews `active_spell` focus colors during Qi charging.
- **`SpellEffectsManager.cs`**:
  - Procedurally spawns 3D VFX for all 10 spells (`FIREBALL`, `SHIELD`, `BARRIER`, `ENERGY_SLASH`, `HEAL`, `LIGHTNING`, `AURA`, `DRAGON_SUMMON`, `MAGIC_FORMATION`, `EARTHQUAKE`).
  - Caches shared `Material` instances per color/blend mode to eliminate GPU memory leaks and shader compilation hitches.
  - Uses shadowless spell point lights (`LightShadows.None`) and re-triggerable `CameraShake.TriggerShake()`.
- **`CultivationHUD.cs`**: Lightweight runtime overlay displaying WebSocket connection status, FPS, current mudra, Qi state, Qi progress bar, active focus, and last cast spell (`H` to toggle).

## Laptop iGPU Tuning (`PC_RPAsset.asset`)
Configured with `1024` main shadow resolution, `2` shadow cascades, disabled additional-light shadows, and `60 FPS` target frame rate to maintain smooth visuals alongside live Python CV on shared-TDP laptops.
