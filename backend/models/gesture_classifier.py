"""
gesture_classifier.py
---------------------
Lightweight GRU-based sequence classifier for dynamic gesture recognition,
with ONNX export support for sub-millisecond CPU inference via ONNX Runtime.
"""

import json
import os
import torch
import torch.nn as nn

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))


class GestureClassifier(nn.Module):
    """
    Compact 1-layer GRU sequence classifier for dynamic hand gesture trajectories.
    Expects input of shape: (batch_size, sequence_length, input_dim).
    Significantly smaller and faster on CPU than a 2-layer LSTM.
    """

    def __init__(self, input_dim: int = 8, num_classes: int = 12, hidden_dim: int = 32, num_layers: int = 1):
        super().__init__()
        self.input_dim = input_dim
        self.num_classes = num_classes
        self.hidden_dim = hidden_dim
        self.num_layers = num_layers

        self.gru = nn.GRU(
            input_size=input_dim,
            hidden_size=hidden_dim,
            num_layers=num_layers,
            batch_first=True,
            dropout=0.15 if num_layers > 1 else 0.0,
        )
        self.fc = nn.Linear(hidden_dim, num_classes)

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        _, hn = self.gru(x)
        return self.fc(hn[-1])


def save_model(model: GestureClassifier, class_map: dict, filepath: str | None = None) -> None:
    if filepath is None:
        filepath = os.path.join(SCRIPT_DIR, "gesture_model.pth")
    state = {
        "state_dict": model.state_dict(),
        "input_dim": model.input_dim,
        "num_classes": model.num_classes,
        "hidden_dim": model.hidden_dim,
        "num_layers": model.num_layers,
        "class_map": class_map,
    }
    torch.save(state, filepath)
    print(f"[INFO] PyTorch model saved to {filepath}")


def export_numpy_gru(
    model: GestureClassifier,
    class_map: dict,
    seq_len: int = 30,
    npz_path: str | None = None,
    class_map_path: str | None = None,
) -> str:
    """
    Export trained 1-layer GRU weights to a compact NumPy .npz archive (~18 KB)
    for sub-millisecond, zero-PyTorch CPU inference.
    """
    import numpy as np

    if npz_path is None:
        npz_path = os.path.join(SCRIPT_DIR, "gesture_model.npz")
    if class_map_path is None:
        class_map_path = os.path.join(SCRIPT_DIR, "gesture_classes.json")

    model.eval()
    sd = model.state_dict()
    np.savez(
        npz_path,
        w_ih=sd["gru.weight_ih_l0"].detach().cpu().numpy().astype(np.float32),
        w_hh=sd["gru.weight_hh_l0"].detach().cpu().numpy().astype(np.float32),
        b_ih=sd["gru.bias_ih_l0"].detach().cpu().numpy().astype(np.float32),
        b_hh=sd["gru.bias_hh_l0"].detach().cpu().numpy().astype(np.float32),
        fc_w=sd["fc.weight"].detach().cpu().numpy().astype(np.float32),
        fc_b=sd["fc.bias"].detach().cpu().numpy().astype(np.float32),
    )

    with open(class_map_path, "w", encoding="utf-8") as f:
        json.dump(
            {
                "seq_len": seq_len,
                "input_dim": model.input_dim,
                "hidden_dim": model.hidden_dim,
                "class_map": {str(k): v for k, v in class_map.items()},
            },
            f,
            indent=2,
        )

    size_kb = os.path.getsize(npz_path) / 1024.0
    print(f"[INFO] Lightweight NumPy GRU exported to {npz_path} ({size_kb:.1f} KB)")
    print(f"[INFO] Class metadata saved to {class_map_path}")
    return npz_path


def export_onnx_model(
    model: GestureClassifier,
    class_map: dict,
    seq_len: int = 30,
    onnx_path: str | None = None,
    class_map_path: str | None = None,
) -> str:
    """Export trained GestureClassifier to ONNX for zero-PyTorch CPU inference."""
    if onnx_path is None:
        onnx_path = os.path.join(SCRIPT_DIR, "gesture_model.onnx")
    if class_map_path is None:
        class_map_path = os.path.join(SCRIPT_DIR, "gesture_classes.json")

    model.eval()
    dummy_input = torch.randn(1, seq_len, model.input_dim, dtype=torch.float32)

    torch.onnx.export(
        model,
        dummy_input,
        onnx_path,
        export_params=True,
        opset_version=17,
        do_constant_folding=True,
        input_names=["input"],
        output_names=["logits"],
        dynamic_axes={"input": {0: "batch_size"}, "logits": {0: "batch_size"}},
        dynamo=False,
    )

    with open(class_map_path, "w", encoding="utf-8") as f:
        json.dump(
            {
                "seq_len": seq_len,
                "input_dim": model.input_dim,
                "class_map": {str(k): v for k, v in class_map.items()},
            },
            f,
            indent=2,
        )

    size_kb = os.path.getsize(onnx_path) / 1024.0
    print(f"[INFO] ONNX model exported to {onnx_path} ({size_kb:.1f} KB)")
    print(f"[INFO] Class metadata saved to {class_map_path}")
    return onnx_path


def load_model(filepath: str | None = None) -> tuple[nn.Module, dict]:
    if filepath is None:
        filepath = os.path.join(SCRIPT_DIR, "gesture_model.pth")

    if not os.path.exists(filepath):
        raise FileNotFoundError(f"No trained model found at {filepath}")

    state = torch.load(filepath, map_location=torch.device("cpu"), weights_only=False)
    model = GestureClassifier(
        input_dim=state["input_dim"],
        num_classes=state["num_classes"],
        hidden_dim=state["hidden_dim"],
        num_layers=state["num_layers"],
    )
    model.load_state_dict(state["state_dict"])
    model.eval()
    return model, state["class_map"]
