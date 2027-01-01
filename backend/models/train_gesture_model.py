"""
train_gesture_model.py
----------------------
Trains the lightweight GRU dynamic gesture classifier and exports it to ONNX
for sub-millisecond CPU inference via ONNX Runtime.

Features:
- Extracts 8 scale- and translation-invariant kinematic features per frame
  over a 30-frame temporal window.
- Combines real user recordings (data/raw, data/processed) with realistic
  synthetic kinematic trajectories so the model works out-of-the-box and
  improves as more real samples are captured.
- Uses copy.deepcopy() for accurate early-stopping checkpoint restoration.
"""

import copy
import glob
import json
import math
import os
import sys
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
if PROJECT_ROOT not in sys.path:
    sys.path.insert(0, PROJECT_ROOT)

DATA_RAW_DIR = os.path.join(PROJECT_ROOT, "data", "raw")
DATA_PROCESSED_DIR = os.path.join(PROJECT_ROOT, "data", "processed")

TARGET_FRAMES = 30
FEATURE_DIM = 8  # [x_rel, y_rel, vx, vy, scale_ratio, sin_angle, cos_angle, speed]

DYNAMIC_CLASSES = [
    "swipe_left",
    "swipe_right",
    "swipe_up",
    "swipe_down",
    "slash_up",
    "slash_down",
    "zoom_in",
    "zoom_out",
    "rotate_cw",
    "rotate_ccw",
    "circle_motion",
    "spiral_motion",
]


def _get_abs_point(frame: dict, lm_id: int) -> tuple[float, float] | None:
    lms = frame.get("landmarks")
    if not lms:
        return None
    # Fast O(1) path when landmarks are ordered by id 0..20 (standard MediaPipe output)
    if lm_id < len(lms) and lms[lm_id].get("id") == lm_id:
        lm = lms[lm_id]
    else:
        lm = next((item for item in lms if item.get("id") == lm_id), None)
        if lm is None:
            return None
    w = frame.get("wrist_absolute")
    if isinstance(w, dict) and "x" in w and "y" in w:
        return float(lm["x"]) + float(w["x"]), float(lm["y"]) + float(w["y"])
    return float(lm["x"]), float(lm["y"])


def extract_kinematic_features(frames: list[dict]) -> np.ndarray:
    """
    Convert a raw sequence of frame dicts into a fixed (TARGET_FRAMES, 8) float32 array:
      [x_rel, y_rel, vx, vy, scale_ratio, sin_angle, cos_angle, speed]
    Pure NumPy (zero PyTorch dependency) so it can run directly in live inference.
    """
    if not frames:
        return np.zeros((TARGET_FRAMES, FEATURE_DIM), dtype=np.float32)

    xs, ys, scales, angles, times = [], [], [], [], []
    for i, f in enumerate(frames):
        w = _get_abs_point(f, 0)
        idx = _get_abs_point(f, 8)
        mcp = _get_abs_point(f, 9)
        if w is None:
            continue
        xs.append(w[0])
        ys.append(w[1])
        t = float(f.get("timestamp", i * 0.033))
        times.append(t)

        if mcp is not None:
            s = math.hypot(mcp[0] - w[0], mcp[1] - w[1])
        elif idx is not None:
            s = math.hypot(idx[0] - w[0], idx[1] - w[1])
        else:
            s = 0.1
        scales.append(max(s, 1e-4))

        if idx is not None:
            angles.append(math.atan2(idx[1] - w[1], idx[0] - w[0]))
        else:
            angles.append(-math.pi / 2.0)

    n = len(xs)
    if n < 2:
        return np.zeros((TARGET_FRAMES, FEATURE_DIM), dtype=np.float32)

    xs = np.array(xs, dtype=np.float32)
    ys = np.array(ys, dtype=np.float32)
    scales = np.array(scales, dtype=np.float32)
    angles = np.unwrap(np.array(angles, dtype=np.float32))
    times = np.array(times, dtype=np.float32)

    # Relative position & scale
    x_rel = xs - xs[0]
    y_rel = ys - ys[0]
    scale_ratio = scales / max(float(scales[0]), 1e-4) - 1.0
    angle_rel = angles - angles[0]

    # Velocities
    dt = np.diff(times, prepend=times[0] - 0.033)
    dt = np.where(dt <= 1e-4, 0.033, dt)
    vx = np.diff(xs, prepend=xs[0]) / dt
    vy = np.diff(ys, prepend=ys[0]) / dt
    speed = np.hypot(vx, vy)

    raw_feats = np.stack(
        [x_rel, y_rel, vx, vy, scale_ratio, np.sin(angle_rel), np.cos(angle_rel), speed],
        axis=1,
    )

    if n == TARGET_FRAMES:
        return raw_feats.astype(np.float32)

    old_idx = np.arange(n, dtype=np.float32)
    new_idx = np.linspace(0, n - 1, TARGET_FRAMES, dtype=np.float32)
    out = np.zeros((TARGET_FRAMES, FEATURE_DIM), dtype=np.float32)
    for c in range(FEATURE_DIM):
        out[:, c] = np.interp(new_idx, old_idx, raw_feats[:, c])
    return out


# Backward-compatible alias
process_sequence = extract_kinematic_features


def _generate_synthetic_sample(class_name: str, rng: np.random.Generator) -> np.ndarray:
    """Generate a realistic noisy kinematic trajectory for a given dynamic gesture class."""
    n = int(rng.integers(18, 45))
    dur = float(rng.uniform(0.35, 1.1))
    if class_name in ("slash_up", "slash_down"):
        dur = float(rng.uniform(0.14, 0.28))

    t = np.linspace(0.0, dur, n, dtype=np.float32)
    u = np.linspace(0.0, 1.0, n, dtype=np.float32)
    # Smooth ease-in-out profile
    ease = 0.5 - 0.5 * np.cos(math.pi * u)

    x = np.zeros(n, dtype=np.float32)
    y = np.zeros(n, dtype=np.float32)
    scale = np.ones(n, dtype=np.float32) * float(rng.uniform(0.09, 0.16))
    angle = np.zeros(n, dtype=np.float32)

    amp = float(rng.uniform(0.22, 0.45))

    if class_name == "swipe_left":
        x = -amp * ease
        y = float(rng.uniform(-0.04, 0.04)) * ease
    elif class_name == "swipe_right":
        x = amp * ease
        y = float(rng.uniform(-0.04, 0.04)) * ease
    elif class_name == "swipe_up":
        y = -amp * ease
        x = float(rng.uniform(-0.04, 0.04)) * ease
    elif class_name == "swipe_down":
        y = amp * ease
        x = float(rng.uniform(-0.04, 0.04)) * ease
    elif class_name == "slash_up":
        amp_s = float(rng.uniform(0.45, 0.72))
        y = -amp_s * ease
        x = float(rng.uniform(-0.08, 0.08)) * ease
    elif class_name == "slash_down":
        amp_s = float(rng.uniform(0.45, 0.72))
        y = amp_s * ease
        x = float(rng.uniform(-0.08, 0.08)) * ease
    elif class_name == "zoom_in":
        scale = scale * (1.0 + float(rng.uniform(0.35, 0.85)) * ease)
    elif class_name == "zoom_out":
        scale = scale * (1.0 - float(rng.uniform(0.30, 0.55)) * ease)
    elif class_name == "rotate_cw":
        angle = float(rng.uniform(0.65, 1.8)) * ease
    elif class_name == "rotate_ccw":
        angle = -float(rng.uniform(0.65, 1.8)) * ease
    elif class_name == "circle_motion":
        r = float(rng.uniform(0.10, 0.22))
        theta0 = float(rng.uniform(0, 2 * math.pi))
        direction = float(rng.choice([-1.0, 1.0]))
        theta = theta0 + direction * float(rng.uniform(1.6 * math.pi, 2.3 * math.pi)) * u
        x = r * (np.cos(theta) - math.cos(theta0))
        y = r * (np.sin(theta) - math.sin(theta0))
    elif class_name == "spiral_motion":
        r0 = float(rng.uniform(0.14, 0.24))
        shrink = bool(rng.integers(0, 2))
        r = r0 * (1.0 - 0.65 * u) if shrink else r0 * (0.35 + 0.85 * u)
        theta0 = float(rng.uniform(0, 2 * math.pi))
        direction = float(rng.choice([-1.0, 1.0]))
        theta = theta0 + direction * float(rng.uniform(2.0 * math.pi, 3.0 * math.pi)) * u
        x = r * np.cos(theta) - r[0] * math.cos(theta0)
        y = r * np.sin(theta) - r[0] * math.sin(theta0)

    # Add realistic MediaPipe jitter
    x += rng.normal(0.0, 0.008, size=n).astype(np.float32)
    y += rng.normal(0.0, 0.008, size=n).astype(np.float32)
    scale = np.clip(scale + rng.normal(0.0, 0.003, size=n).astype(np.float32), 0.02, 1.0)
    angle += rng.normal(0.0, 0.03, size=n).astype(np.float32)

    dt = np.diff(t, prepend=t[0] - (dur / max(n - 1, 1)))
    dt = np.where(dt <= 1e-4, 0.033, dt)
    vx = np.diff(x, prepend=x[0]) / dt
    vy = np.diff(y, prepend=y[0]) / dt
    speed = np.hypot(vx, vy)
    scale_ratio = scale / max(float(scale[0]), 1e-4) - 1.0

    raw = np.stack([x, y, vx, vy, scale_ratio, np.sin(angle), np.cos(angle), speed], axis=1)
    old_idx = np.arange(n, dtype=np.float32)
    new_idx = np.linspace(0, n - 1, TARGET_FRAMES, dtype=np.float32)
    out = np.zeros((TARGET_FRAMES, FEATURE_DIM), dtype=np.float32)
    for c in range(FEATURE_DIM):
        out[:, c] = np.interp(new_idx, old_idx, raw[:, c])
    return out


def build_dataset(samples_per_synthetic_class: int = 120, seed: int = 42):
    """Build combined dataset from real recordings (matching canonical classes) + synthetic trajectories."""
    rng = np.random.default_rng(seed)
    X, y = [], []
    class_names = list(DYNAMIC_CLASSES)

    # 1. Load any real user recordings matching canonical dynamic gesture names
    real_count = 0
    for base_dir in (DATA_RAW_DIR, DATA_PROCESSED_DIR):
        if not os.path.exists(base_dir):
            continue
        for user_folder in os.listdir(base_dir):
            user_path = os.path.join(base_dir, user_folder)
            if not os.path.isdir(user_path):
                continue
            for gesture_folder in os.listdir(user_path):
                gesture_path = os.path.join(user_path, gesture_folder)
                if not os.path.isdir(gesture_path):
                    continue
                canonical = gesture_folder.lower()
                if canonical == "circle":
                    canonical = "circle_motion"
                if canonical not in class_names:
                    continue
                class_id = class_names.index(canonical)
                for file_path in glob.glob(os.path.join(gesture_path, "*.json")):
                    try:
                        with open(file_path, "r", encoding="utf-8") as f:
                            data = json.load(f)
                        frames = data.get("frames", [])
                        if len(frames) >= 5:
                            X.append(extract_kinematic_features(frames))
                            y.append(class_id)
                            real_count += 1
                    except Exception:
                        continue

    # 2. Generate synthetic augmented trajectories for every canonical class
    for class_id, cname in enumerate(class_names):
        for _ in range(samples_per_synthetic_class):
            X.append(_generate_synthetic_sample(cname, rng))
            y.append(class_id)

    X_arr = np.array(X, dtype=np.float32)
    y_arr = np.array(y, dtype=np.int64)
    class_map = {i: name for i, name in enumerate(class_names)}
    print(f"[INFO] Dataset ready: {len(X_arr)} sequences ({real_count} real + {len(X_arr) - real_count} synthetic), {len(class_names)} classes.")
    return X_arr, y_arr, class_map


def main():
    import torch
    import torch.nn as nn
    import torch.optim as optim
    from torch.utils.data import TensorDataset, DataLoader, random_split
    from sklearn.metrics import classification_report
    from backend.models.gesture_classifier import GestureClassifier, save_model, export_numpy_gru

    torch.manual_seed(42)
    X_arr, y_arr, class_map = build_dataset(samples_per_synthetic_class=120)

    dataset = TensorDataset(torch.tensor(X_arr), torch.tensor(y_arr))
    val_size = max(1, int(len(dataset) * 0.2))
    train_size = len(dataset) - val_size
    train_dataset, val_dataset = random_split(dataset, [train_size, val_size])

    train_loader = DataLoader(train_dataset, batch_size=32, shuffle=True)
    val_loader = DataLoader(val_dataset, batch_size=64, shuffle=False)

    model = GestureClassifier(input_dim=FEATURE_DIM, num_classes=len(class_map), hidden_dim=32, num_layers=1)
    criterion = nn.CrossEntropyLoss()
    optimizer = optim.Adam(model.parameters(), lr=0.004)

    epochs = 60
    patience = 10
    best_val_loss = float("inf")
    epochs_no_improve = 0
    best_model_state = None

    print(f"[INFO] Training lightweight GRU ({sum(p.numel() for p in model.parameters())} params)...")
    for epoch in range(epochs):
        model.train()
        train_loss, train_correct, train_total = 0.0, 0, 0
        for bx, by in train_loader:
            optimizer.zero_grad()
            out = model(bx)
            loss = criterion(out, by)
            loss.backward()
            optimizer.step()
            train_loss += loss.item()
            train_total += by.size(0)
            train_correct += (out.argmax(dim=1) == by).sum().item()

        train_loss /= max(len(train_loader), 1)
        train_acc = 100.0 * train_correct / max(train_total, 1)

        model.eval()
        val_loss, val_correct, val_total = 0.0, 0, 0
        with torch.no_grad():
            for bx, by in val_loader:
                out = model(bx)
                val_loss += criterion(out, by).item()
                val_total += by.size(0)
                val_correct += (out.argmax(dim=1) == by).sum().item()

        val_loss /= max(len(val_loader), 1)
        val_acc = 100.0 * val_correct / max(val_total, 1)

        if (epoch + 1) % 5 == 0 or epoch == 0:
            print(f"Epoch {epoch+1:02d} | Train Loss: {train_loss:.4f} Acc: {train_acc:.1f}% | Val Loss: {val_loss:.4f} Acc: {val_acc:.1f}%")

        if val_loss < best_val_loss:
            best_val_loss = val_loss
            epochs_no_improve = 0
            # Deep copy so tensor weights are preserved accurately
            best_model_state = copy.deepcopy(model.state_dict())
        else:
            epochs_no_improve += 1
            if epochs_no_improve >= patience:
                print(f"[INFO] Early stopping at epoch {epoch+1}. Best Val Loss: {best_val_loss:.4f}")
                break

    if best_model_state is not None:
        model.load_state_dict(best_model_state)

    # Evaluation
    model.eval()
    all_preds, all_targets = [], []
    with torch.no_grad():
        for bx, by in val_loader:
            preds = model(bx).argmax(dim=1)
            all_preds.extend(preds.cpu().numpy())
            all_targets.extend(by.cpu().numpy())

    target_names = [class_map[i] for i in range(len(class_map))]
    print("\n" + classification_report(all_targets, all_preds, target_names=target_names, zero_division=0))

    save_model(model, class_map)
    export_numpy_gru(model, class_map, seq_len=TARGET_FRAMES)


if __name__ == "__main__":
    main()
