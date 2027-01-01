"""
inference_runner.py
-------------------
SymbiotixEngine — Real-Time Hand Tracking & Cultivation Spell Inference Loop

Optimized for shared-TDP laptops (e.g., Intel i7-1185G7 + Iris Xe):
  - Runs MediaPipe Tasks HandLandmarker (LIVE_STREAM mode) at 640x480 @ 30 FPS.
  - Uses zero-IPC in-process broadcasting when launched via start.py (<1ms latency).
  - Applies One-Euro smoothing, palm-normalized 11-mudra detection + 3-frame consensus,
    wrist-absolute velocity/Qi charging, $1 rune recognition, dual-hand & combo engines,
    and ONNX Runtime GRU dynamic gesture classification.
"""

import os
import sys
import time
import traceback
import urllib.parse
import urllib.request
from collections import deque
from typing import Callable

if sys.platform == "win32":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if PROJECT_ROOT not in sys.path:
    sys.path.insert(0, PROJECT_ROOT)

import backend.config as config

SERVER_URL = f"http://localhost:{config.WS_PORT}/send_command"


def _http_post_command(payload: dict) -> bool:
    """Fallback HTTP POST when inference_runner.py is executed standalone."""
    try:
        params = urllib.parse.urlencode({k: str(v) for k, v in payload.items()})
        req = urllib.request.Request(f"{SERVER_URL}?{params}", method="POST")
        with urllib.request.urlopen(req, timeout=0.2) as resp:
            return resp.status == 200
    except Exception:
        return False


def run_inference(
    broadcast_fn: Callable[[dict], bool] | None = None,
    camera_index: int = config.CAMERA_INDEX,
    enable_audio: bool = config.ENABLE_AUDIO_DEFAULT,
    enable_vfx2d: bool = config.ENABLE_VFX2D_DEFAULT,
    headless: bool = False,
    demo_mode: bool = False,
) -> None:
    emit = broadcast_fn if broadcast_fn is not None else _http_post_command

    if demo_mode:
        run_demo_mode(emit)
        return

    print("[INFERENCE] Starting SymbiotixEngine Inference Runner...")

    try:
        import cv2
        from backend.capture.webcam_capture import (
            initialize_camera,
            initialize_hands,
            process_frame,
            extract_landmarks,
            draw_landmarks,
            preprocess_frame_gpu,
            OPENCL_ACTIVE,
        )
        from backend.capture.sequence_buffer import SequenceBuffer
        from backend.filters.one_euro_filter import HandLandmarksFilter
        from backend.core.gesture_engine import GestureEngine, GestureSmoother
        from backend.gestures.dynamic_gesture_engine import HybridDynamicGestureEngine
        from backend.runes.dollar_one_recognizer import DollarOneRecognizer
        from backend.dual_hand.dual_hand_engine import DualHandEngine
        from backend.combos.combo_engine import ComboEngine
        from backend.spells.spell_engine import SpellEngine
        from backend.events.event_bus import event_bus
        import backend.intensity.intensity_analysis as intensity_analysis
    except ImportError as e:
        print(f"[ERROR] Missing dependency: {e}")
        traceback.print_exc()
        run_demo_mode(emit)
        return

    # Optional AudioManager (lightweight, non-blocking)
    audio_mgr = None
    if enable_audio:
        try:
            from backend.audio.audio_manager import AudioManager
            audio_mgr = AudioManager()
        except Exception as e:
            print(f"[WARN] AudioManager disabled: {e}")

    # Opt-in 2D Pygame/Arcade VFX visualizer (off by default to preserve laptop CPU/iGPU budget)
    if enable_vfx2d:
        try:
            from backend.effects.effect_manager import effect_manager
            effect_manager.run_window()
        except Exception as e:
            print(f"[WARN] 2D VFX visualizer disabled: {e}")

    # Open webcam at 640x480 @ 30 FPS
    cap = None
    try:
        cap = initialize_camera(index=camera_index, width=config.FRAME_WIDTH, height=config.FRAME_HEIGHT)
    except RuntimeError:
        try:
            print(f"[WARN] Camera {camera_index} failed. Trying index 1...")
            cap = initialize_camera(index=1, width=config.FRAME_WIDTH, height=config.FRAME_HEIGHT)
        except RuntimeError as e:
            print(f"[ERROR] {e}\n[INFERENCE] Falling back to DEMO mode.")
            run_demo_mode(emit)
            return

    # Initialize MediaPipe Tasks HandLandmarker (LIVE_STREAM mode)
    try:
        hands, mp_drawing, mp_hands = initialize_hands(live_stream=True)
    except Exception as e:
        print(f"[ERROR] MediaPipe HandLandmarker init failed: {e}")
        if cap and cap.isOpened():
            cap.release()
        run_demo_mode(emit)
        return

    # Initialize Cultivation Engines
    static_engine = GestureEngine()
    gesture_smoother = GestureSmoother(window_size=3)
    dynamic_engine = HybridDynamicGestureEngine()
    rune_recognizer = DollarOneRecognizer()
    dual_hand_engine = DualHandEngine()
    combo_engine = ComboEngine()
    spell_engine = SpellEngine()

    hand_filters = {
        "left": HandLandmarksFilter(),
        "right": HandLandmarksFilter(),
    }
    buffer = SequenceBuffer()

    shared = {
        "hand_x": 0.5,
        "hand_y": 0.5,
        "hand_z": 0.0,
        "has_hand": False,
        "is_drawing": False,
        "draw_x": 0.5,
        "draw_y": 0.5,
        "rune_progress": 0.0,
    }

    def on_spell_cast(payload: dict) -> None:
        unity_payload = {
            "command": payload.get("command", "idle"),
            "intensity": round(float(payload.get("intensity", 0.0)), 4),
            "gesture": payload.get("gesture", "UNKNOWN"),
            "dynamic_gesture": payload.get("dynamic_gesture", "none"),
            "rune": payload.get("rune", "NONE"),
            "spell": payload.get("spell", "NONE"),
            "active_spell": payload.get("spell", "NONE"),
            "state": payload.get("state", "CASTING"),
            "qi_level": round(float(spell_engine.qi_level), 2),
            "velocity": round(float(payload.get("velocity", 0.0)), 4),
            "confidence": round(float(payload.get("confidence", 0.95)), 4),
            "hand_x": shared["hand_x"],
            "hand_y": shared["hand_y"],
            "hand_z": shared["hand_z"],
            "has_hand": shared["has_hand"],
            "is_drawing": False,
            "draw_x": shared["draw_x"],
            "draw_y": shared["draw_y"],
            "rune_progress": 0.0,
        }
        emit(unity_payload)
        print(f"[SPELL] Cast -> {unity_payload['spell']} (intensity={unity_payload['intensity']:.2f}, rune={unity_payload['rune']})")

    event_bus.subscribe("spell_cast", on_spell_cast)

    drawing_trajectory: list[tuple[float, float]] = []
    rolling_motion_buf: deque[dict] = deque(maxlen=20)
    last_midair_dynamic_time = 0.0
    is_drawing = False
    idle_frames = 0
    max_idle_frames = 15
    total_frames = 0

    frame_budget = 1.0 / max(config.TARGET_CV_FPS, 1)
    fps_ema = float(config.TARGET_CV_FPS)
    last_loop_time = time.perf_counter()

    print(f"[INFERENCE] [OK] Live loop running at {config.FRAME_WIDTH}x{config.FRAME_HEIGHT} (infer {config.INFERENCE_WIDTH}x{config.INFERENCE_HEIGHT} @ {config.TARGET_CV_FPS} FPS, OpenCL GPU={OPENCL_ACTIVE}). Press Q to quit.")

    try:
        while True:
            loop_start = time.perf_counter()
            dt_loop = loop_start - last_loop_time
            last_loop_time = loop_start
            if dt_loop > 0:
                fps_ema = 0.9 * fps_ema + 0.1 * (1.0 / dt_loop)

            ret, raw_frame = cap.read()
            if not ret:
                time.sleep(0.01)
                continue

            # Offload flip + 320x240 downscale + BGR->RGB conversion to Intel Iris Xe via OpenCL
            frame, infer_rgb = preprocess_frame_gpu(
                raw_frame,
                flip=True,
                resize_to=(config.INFERENCE_WIDTH, config.INFERENCE_HEIGHT),
            )
            results = process_frame(frame, hands, rgb_frame=infer_rgb)
            if not headless:
                draw_landmarks(frame, results, mp_drawing, mp_hands)

            spell_engine.update()

            hand_data_list = extract_landmarks(results)
            timestamp = time.time()

            if hand_data_list:
                for hd in hand_data_list:
                    h_label = hd["hand"]
                    if h_label not in hand_filters:
                        hand_filters[h_label] = HandLandmarksFilter()
                    hd["landmarks"] = hand_filters[h_label].filter(hd["landmarks"], timestamp)

                primary_hand = hand_data_list[0]
                h_label = primary_hand["hand"]

                shared["hand_x"] = round(primary_hand["wrist_absolute"]["x"], 4)
                shared["hand_y"] = round(primary_hand["wrist_absolute"]["y"], 4)
                shared["hand_z"] = round(primary_hand["wrist_absolute"]["z"], 4)
                shared["has_hand"] = True

                gesture_res = static_engine.analyze(primary_hand["landmarks"])
                primary_gesture = gesture_smoother.smooth(gesture_res["gesture"])
                primary_confidence = gesture_res["confidence"]

                event_bus.publish(
                    "gesture_detected",
                    hand=h_label,
                    gesture=primary_gesture,
                    confidence=primary_confidence,
                )

                frame_record = {
                    "timestamp": round(timestamp, 4),
                    "hand": h_label,
                    "landmarks": primary_hand["landmarks"],
                    "wrist_absolute": primary_hand["wrist_absolute"],
                }
                buffer.add_frame(frame_record)
                rolling_motion_buf.append(frame_record)
                idle_frames = 0
                total_frames += 1

                # Real wrist-absolute velocity & live intensity
                velocity = 0.0
                if len(buffer) > 1:
                    prev_frame = buffer.get_sequence()[-2]
                    velocity = intensity_analysis.compute_frame_velocity(prev_frame, frame_record)

                live_intensity = max(0.5, min(velocity * 4.0 + 0.5, 5.0))
                event_bus.publish("intensity_changed", velocity=velocity, intensity_val=live_intensity)

                # Rune drawing (POINTING or PINCH)
                if primary_gesture in ("POINTING", "PINCH"):
                    if not is_drawing:
                        is_drawing = True
                        drawing_trajectory = []
                        rolling_motion_buf.clear()
                        print(f"[RUNE] Drawing seal with {h_label} hand...")

                    idx_lm = next((lm for lm in primary_hand["landmarks"] if lm["id"] == 8), None)
                    if idx_lm is not None:
                        abs_x = idx_lm["x"] + primary_hand["wrist_absolute"]["x"]
                        abs_y = idx_lm["y"] + primary_hand["wrist_absolute"]["y"]
                        drawing_trajectory.append((abs_x, abs_y))
                        shared["is_drawing"] = True
                        shared["draw_x"] = round(abs_x, 4)
                        shared["draw_y"] = round(abs_y, 4)
                        shared["rune_progress"] = round(min(1.0, len(drawing_trajectory) / 24.0), 3)
                else:
                    if is_drawing:
                        is_drawing = False
                        shared["is_drawing"] = False
                        shared["rune_progress"] = 0.0
                        if len(drawing_trajectory) >= 12:
                            rune_res = rune_recognizer.recognize(drawing_trajectory)
                            if rune_res["confidence"] > 0.72:
                                print(f"[RUNE] Recognized {rune_res['rune']} (conf={rune_res['confidence']:.2f})")
                                event_bus.publish(
                                    "rune_detected",
                                    rune=rune_res["rune"],
                                    confidence=rune_res["confidence"],
                                )
                        drawing_trajectory = []

                # Continuous mid-air sliding-window dynamic gesture detection (no need to leave frame!)
                if (
                    not is_drawing
                    and len(rolling_motion_buf) >= 12
                    and total_frames % 5 == 0
                    and (timestamp - last_midair_dynamic_time) >= 1.1
                ):
                    motion_res = dynamic_engine.recognize(list(rolling_motion_buf))
                    if motion_res["motion"] != "unknown" and motion_res["confidence"] >= 0.82:
                        print(f"[MID-AIR] Dynamic Gesture: {motion_res['motion']} (conf={motion_res['confidence']:.2f})")
                        event_bus.publish(
                            "dynamic_gesture_detected",
                            motion=motion_res["motion"],
                            confidence=motion_res["confidence"],
                        )
                        rolling_motion_buf.clear()
                        last_midair_dynamic_time = timestamp

                # Dual-hand mudras
                if len(hand_data_list) >= 2:
                    left_hd = next((h for h in hand_data_list if h["hand"] == "left"), None)
                    right_hd = next((h for h in hand_data_list if h["hand"] == "right"), None)
                    if left_hd and right_hd:
                        left_res = static_engine.analyze(left_hd["landmarks"])
                        right_res = static_engine.analyze(right_hd["landmarks"])
                        dual_spell = dual_hand_engine.analyze(left_res["gesture"], right_res["gesture"])
                        if dual_spell:
                            event_bus.publish("dual_hand_detected", spell_name=dual_spell)

                # Combo sequences
                combo_spell = combo_engine.update(primary_gesture)
                if combo_spell:
                    event_bus.publish("combo_detected", spell_name=combo_spell)

                # Draw rune trail
                if not headless and is_drawing and len(drawing_trajectory) > 1:
                    fh, fw = frame.shape[:2]
                    for i in range(1, len(drawing_trajectory)):
                        p1 = (int(drawing_trajectory[i - 1][0] * fw), int(drawing_trajectory[i - 1][1] * fh))
                        p2 = (int(drawing_trajectory[i][0] * fw), int(drawing_trajectory[i][1] * fh))
                        cv2.line(frame, p1, p2, (0, 215, 255), 3, cv2.LINE_AA)

                # Stream live tracking payload (every frame when drawing runes for silky 3D brush, else every 2nd frame)
                if is_drawing or total_frames % 2 == 0:
                    lm_flat = []
                    for lm in primary_hand["landmarks"]:
                        lm_flat.extend([round(lm["x"], 4), round(lm["y"], 4), round(lm["z"], 4)])
                    live_payload = {
                        "command": "tracking",
                        "intensity": round(live_intensity, 4),
                        "gesture": primary_gesture,
                        "dynamic_gesture": "none",
                        "rune": spell_engine.active_rune or "NONE",
                        "spell": "NONE",
                        "active_spell": spell_engine.active_spell or "NONE",
                        "state": spell_engine.state,
                        "qi_level": round(float(spell_engine.qi_level), 2),
                        "velocity": round(velocity, 4),
                        "confidence": round(primary_confidence, 4),
                        "hand_x": shared["hand_x"],
                        "hand_y": shared["hand_y"],
                        "hand_z": shared["hand_z"],
                        "has_hand": True,
                        "is_drawing": shared["is_drawing"],
                        "draw_x": shared["draw_x"],
                        "draw_y": shared["draw_y"],
                        "rune_progress": shared["rune_progress"],
                        "landmarks_flat": lm_flat,
                    }
                    emit(live_payload)

                if not headless:
                    fh, fw = frame.shape[:2]
                    active_sp = spell_engine.active_spell or "NONE"
                    hud1 = f"Mudra: {primary_gesture} | State: {spell_engine.state} | Focus: {active_sp}"
                    hud2 = f"Qi: {spell_engine.qi_level:.1f} | Vel: {velocity:.2f} | Int: {live_intensity:.2f} | FPS: {fps_ema:.0f}"
                    cv2.rectangle(frame, (0, fh - 60), (fw, fh), (15, 15, 25), -1)
                    cv2.putText(frame, hud1, (10, fh - 36), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0, 255, 128), 1, cv2.LINE_AA)
                    cv2.putText(frame, hud2, (10, fh - 12), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0, 200, 255), 1, cv2.LINE_AA)
            else:
                shared["has_hand"] = False
                shared["is_drawing"] = False
                shared["rune_progress"] = 0.0
                idle_frames += 1

                if is_drawing:
                    is_drawing = False
                    if len(drawing_trajectory) >= 12:
                        rune_res = rune_recognizer.recognize(drawing_trajectory)
                        if rune_res["confidence"] > 0.72:
                            event_bus.publish(
                                "rune_detected",
                                rune=rune_res["rune"],
                                confidence=rune_res["confidence"],
                            )
                    drawing_trajectory = []
                rolling_motion_buf.clear()

            # Completed dynamic gesture sequence
            if idle_frames > max_idle_frames and len(buffer) > 8:
                seq_data = buffer.get_sequence()
                motion_res = dynamic_engine.recognize(seq_data)
                if motion_res["motion"] != "unknown":
                    print(f"[INFERENCE] Dynamic Gesture: {motion_res['motion']} (conf={motion_res['confidence']:.2f})")
                    event_bus.publish(
                        "dynamic_gesture_detected",
                        motion=motion_res["motion"],
                        confidence=motion_res["confidence"],
                    )
                buffer.clear()
            elif idle_frames > max_idle_frames:
                if idle_frames == max_idle_frames + 1:
                    gesture_smoother.reset()
                    event_bus.publish("spell_idle", spell=None, state="IDLE", qi=0.0)
                    spell_engine.change_state("IDLE")
                    emit({
                        "command": "idle",
                        "intensity": 0.0,
                        "gesture": "UNKNOWN",
                        "dynamic_gesture": "unknown",
                        "rune": "NONE",
                        "spell": "NONE",
                        "active_spell": "NONE",
                        "state": "IDLE",
                        "qi_level": 0.0,
                        "velocity": 0.0,
                        "confidence": 0.0,
                        "hand_x": 0.5,
                        "hand_y": 0.5,
                        "hand_z": 0.0,
                        "has_hand": False,
                    })
                buffer.clear()

            if not headless:
                cv2.imshow("SymbiotixEngine — Hand Tracking", frame)
                key = cv2.waitKey(1) & 0xFF
                if key == ord("q") or key == 27:
                    print("[INFERENCE] Quit signal received.")
                    break

            # Frame pacing to respect laptop 28W shared CPU+iGPU thermal budget
            elapsed = time.perf_counter() - loop_start
            if elapsed < frame_budget:
                time.sleep(frame_budget - elapsed)

    except KeyboardInterrupt:
        print("\n[INFERENCE] Interrupted by user.")
    except Exception as e:
        print(f"[ERROR] Inference loop crashed: {e}")
        traceback.print_exc()
    finally:
        print("[INFERENCE] Cleaning up resources...")
        try:
            if hands:
                hands.close()
        except Exception:
            pass
        try:
            if cap and cap.isOpened():
                cap.release()
        except Exception:
            pass
        if not headless:
            try:
                cv2.destroyAllWindows()
            except Exception:
                pass
        print("[INFERENCE] [OK] Cleanup complete.")


def run_demo_mode(emit: Callable[[dict], bool] = _http_post_command) -> None:
    """Fallback demo mode when no webcam is available."""
    import random

    print("[DEMO] Running in demo mode — broadcasting simulated spells every 3s. Press Ctrl+C to stop.")
    gestures = ["zoom_in", "zoom_out", "swipe_left", "swipe_right", "rotate_cw", "rotate_ccw"]
    spells = ["FIREBALL", "SHIELD", "ENERGY_SLASH", "HEAL", "LIGHTNING", "AURA", "DRAGON_SUMMON", "MAGIC_FORMATION", "EARTHQUAKE", "BARRIER"]

    try:
        while True:
            time.sleep(3.0)
            gesture = random.choice(gestures)
            spell = random.choice(spells)
            intensity = round(random.uniform(1.0, 2.5), 4)
            payload = {
                "command": gesture,
                "intensity": intensity,
                "gesture": "OPEN_PALM",
                "dynamic_gesture": gesture,
                "rune": "NONE",
                "spell": spell,
                "active_spell": spell,
                "state": "CASTING",
                "qi_level": 25.0,
                "velocity": round(random.uniform(0.3, 1.0), 4),
                "confidence": 0.95,
                "hand_x": round(random.uniform(0.3, 0.7), 4),
                "hand_y": round(random.uniform(0.3, 0.7), 4),
                "hand_z": 0.0,
                "has_hand": True,
            }
            emit(payload)
            print(f"[DEMO] Broadcast: {spell} (cmd={gesture}, intensity={intensity:.2f})")
    except KeyboardInterrupt:
        print("\n[DEMO] Stopped.")


if __name__ == "__main__":
    run_inference()
