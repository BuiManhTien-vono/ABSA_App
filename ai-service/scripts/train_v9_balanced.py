"""
HIGEN-ABSA v9 Balanced Training & Threshold Calibration Pipeline (HC-03 Fix)
===========================================================================
Giải quyết triệt để vấn đề mất cân bằng nhãn (Micro-Sentiment Macro-F1 = 44.49%,
14/17 nhãn *_NEU = 0%, Performance_Functionality__NEG Recall = 57.0% ở v8) bằng:
  1. Asymmetric Loss (ASL) + Class-Balanced pos_weight cho 3 đầu đa nhãn
     (macro, micro, micro_sentiment).
  2. Class-Balanced Focal Cross-Entropy cho đầu overall (POS / NEG / NEU / MIXED).
  3. Rare-Class Oversampling (WeightedRandomSampler) kết hợp dữ liệu hiệu đính
     Human-in-the-Loop xuất từ GET /api/v1/inference/feedback/export-jsonl.
  4. Constrained Threshold Calibration (giới hạn ngưỡng trong [0.35, 0.78] và
     ràng buộc min_support để tránh hiện tượng ngưỡng 0.90/0.10 như ở v8).
  5. Tùy chọn xuất trực tiếp ONNX (FP32 & INT8 Dynamic Quantization) cho .NET 10.

Ví dụ chạy:
    python scripts/train_v9_balanced.py \
        --train-jsonl data/train.jsonl \
        --dev-jsonl data/dev.jsonl \
        --feedback-jsonl data/human_feedback.jsonl \
        --base-model-dir models/visobert_absa_v8 \
        --output-dir models/visobert_absa_v9 \
        --epochs 5 --batch-size 16 --export-onnx
"""

from __future__ import annotations

import argparse
import json
import math
import random
import sys
from collections import Counter
from pathlib import Path
from typing import Any

import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F
from torch.utils.data import DataLoader, Dataset, WeightedRandomSampler
from transformers import AutoTokenizer, get_cosine_schedule_with_warmup

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from app.core.model_bundle import MultiTaskABSA, load_json  # noqa: E402


# ---------------------------------------------------------------------------
# 1. Imbalance-Aware Loss Functions (ASL + Class-Balanced Focal CE)
# ---------------------------------------------------------------------------

class AsymmetricMultiLabelLoss(nn.Module):
    """Asymmetric Loss (Ridnik et al., ICCV 2021) + clamped positive weights.

    Giảm mạnh đóng góp gradient từ các mẫu âm tính dễ (easy negatives) và lớp
    đa số POS, giúp mô hình học tốt các nhãn hiếm *_NEU, AfterSales_Complaint,
    Spam_Noise và các lớp NEG bị bỏ sót cao.
    """

    def __init__(
        self,
        gamma_neg: float = 4.0,
        gamma_pos: float = 1.0,
        clip: float = 0.05,
        pos_weight: torch.Tensor | None = None,
        eps: float = 1e-8,
    ) -> None:
        super().__init__()
        self.gamma_neg = gamma_neg
        self.gamma_pos = gamma_pos
        self.clip = clip
        self.eps = eps
        if pos_weight is not None:
            self.register_buffer("pos_weight", pos_weight)
        else:
            self.pos_weight = None

    def forward(self, logits: torch.Tensor, targets: torch.Tensor) -> torch.Tensor:
        xs_pos = torch.sigmoid(logits)
        xs_neg = 1.0 - xs_pos

        if self.clip > 0:
            xs_neg = (xs_neg + self.clip).clamp(max=1.0)

        los_pos = targets * torch.log(xs_pos.clamp(min=self.eps))
        los_neg = (1.0 - targets) * torch.log(xs_neg.clamp(min=self.eps))

        if self.pos_weight is not None:
            los_pos = los_pos * self.pos_weight

        pt = xs_pos * targets + xs_neg * (1.0 - targets)
        one_sided_gamma = self.gamma_pos * targets + self.gamma_neg * (1.0 - targets)
        one_sided_w = torch.pow((1.0 - pt).clamp(min=0.0), one_sided_gamma)

        loss = -(los_pos + los_neg) * one_sided_w
        return loss.mean()


class ClassBalancedFocalCrossEntropy(nn.Module):
    """Focal Cross-Entropy với trọng số Effective Number of Samples (Cui et al.)."""

    def __init__(self, class_weights: torch.Tensor, gamma: float = 2.0) -> None:
        super().__init__()
        self.register_buffer("class_weights", class_weights)
        self.gamma = gamma

    def forward(self, logits: torch.Tensor, targets: torch.Tensor) -> torch.Tensor:
        ce = F.cross_entropy(logits, targets, weight=self.class_weights, reduction="none")
        pt = torch.exp(-ce)
        focal = ((1.0 - pt) ** self.gamma) * ce
        return focal.mean()


def compute_effective_pos_weights(
    matrix: np.ndarray,
    beta: float = 0.999,
    max_weight: float = 10.0,
) -> torch.Tensor:
    """Tính trọng số dương cân bằng lớp từ số mẫu hiệu dụng (1 - beta) / (1 - beta^n)."""
    pos_counts = matrix.sum(axis=0)
    total = max(len(matrix), 1)
    weights = np.ones_like(pos_counts, dtype=np.float32)

    for i, n_pos in enumerate(pos_counts):
        if n_pos <= 0:
            weights[i] = 2.0
            continue
        eff_pos = (1.0 - beta ** n_pos) / (1.0 - beta)
        n_neg = max(total - n_pos, 1.0)
        eff_neg = (1.0 - beta ** n_neg) / (1.0 - beta)
        raw = eff_neg / max(eff_pos, 1e-6)
        weights[i] = float(np.clip(math.sqrt(raw), 1.0, max_weight))

    return torch.tensor(weights, dtype=torch.float32)


def compute_overall_class_weights(
    overall_ids: list[int],
    num_classes: int,
    beta: float = 0.999,
    max_weight: float = 6.0,
) -> torch.Tensor:
    counts = Counter(overall_ids)
    weights = []
    for c in range(num_classes):
        n = max(counts.get(c, 0), 1)
        eff = (1.0 - beta ** n) / (1.0 - beta)
        weights.append(1.0 / max(eff, 1e-6))
    arr = np.array(weights, dtype=np.float32)
    arr = arr / arr.mean()
    arr = np.clip(arr, 0.5, max_weight)
    return torch.tensor(arr, dtype=torch.float32)


# ---------------------------------------------------------------------------
# 2. Dataset & Rare-Class Oversampling
# ---------------------------------------------------------------------------

def load_jsonl(path: Path) -> list[dict[str, Any]]:
    rows: list[dict[str, Any]] = []
    with path.open("r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if line:
                rows.append(json.loads(line))
    return rows


class AbsaJsonlDataset(Dataset):
    def __init__(
        self,
        records: list[dict[str, Any]],
        label_config: dict[str, Any],
        tokenizer: Any,
        max_length: int = 256,
    ) -> None:
        self.records = records
        self.tokenizer = tokenizer
        self.max_length = max_length

        self.macro_to_idx = {k: i for i, k in enumerate(label_config["macros"])}
        self.micro_to_idx = {k: i for i, k in enumerate(label_config["micros"])}
        self.ms_to_idx = {k: i for i, k in enumerate(label_config["micro_sentiments"])}
        self.overall_to_idx = {k: i for i, k in enumerate(label_config["overalls"])}

        self.macro_mat = np.zeros((len(records), len(self.macro_to_idx)), dtype=np.float32)
        self.micro_mat = np.zeros((len(records), len(self.micro_to_idx)), dtype=np.float32)
        self.ms_mat = np.zeros((len(records), len(self.ms_to_idx)), dtype=np.float32)
        self.overall_ids: list[int] = []

        for idx, rec in enumerate(records):
            for m in rec.get("macros", []):
                if m in self.macro_to_idx:
                    self.macro_mat[idx, self.macro_to_idx[m]] = 1.0
            for mi in rec.get("micros", []):
                if mi in self.micro_to_idx:
                    self.micro_mat[idx, self.micro_to_idx[mi]] = 1.0
            for ms in rec.get("micro_sentiments", []):
                if ms in self.ms_to_idx:
                    self.ms_mat[idx, self.ms_to_idx[ms]] = 1.0
            ov = str(rec.get("overall", "NEU")).upper()
            self.overall_ids.append(self.overall_to_idx.get(ov, 0))

    def build_rare_class_sampler_weights(self) -> list[float]:
        """Tăng trọng số lấy mẫu cho bình luận chứa nhãn hiếm (*_NEU, NEG yếu, Spam, AfterSales)."""
        ms_counts = self.ms_mat.sum(axis=0)
        ov_counts = Counter(self.overall_ids)
        total = max(len(self.records), 1)
        weights: list[float] = []

        for i in range(len(self.records)):
            active_ms = np.where(self.ms_mat[i] > 0.5)[0]
            if len(active_ms) > 0:
                rarest_ms = min(ms_counts[j] for j in active_ms)
                w_ms = math.sqrt(total / max(rarest_ms, 1.0))
            else:
                w_ms = 1.0

            ov_id = self.overall_ids[i]
            w_ov = math.sqrt(total / max(ov_counts[ov_id], 1.0))

            # Nhân thêm hệ số cho nhãn hiệu đính từ CSKH (human_feedback)
            source_boost = 1.5 if self.records[i].get("source") == "human_feedback" else 1.0
            weights.append(float(min(max(w_ms, w_ov) * source_boost, 12.0)))

        return weights

    def __len__(self) -> int:
        return len(self.records)

    def __getitem__(self, idx: int) -> dict[str, Any]:
        text = str(self.records[idx].get("text", "")).strip()
        enc = self.tokenizer(
            text,
            truncation=True,
            max_length=self.max_length,
            padding="max_length",
            return_tensors="pt",
        )
        return {
            "input_ids": enc["input_ids"].squeeze(0),
            "attention_mask": enc["attention_mask"].squeeze(0),
            "macro": torch.tensor(self.macro_mat[idx], dtype=torch.float32),
            "micro": torch.tensor(self.micro_mat[idx], dtype=torch.float32),
            "micro_sentiment": torch.tensor(self.ms_mat[idx], dtype=torch.float32),
            "overall": torch.tensor(self.overall_ids[idx], dtype=torch.long),
        }


# ---------------------------------------------------------------------------
# 3. Constrained Threshold Calibration (Chống ngưỡng 0.90 / 0.10 như ở v8)
# ---------------------------------------------------------------------------

def calibrate_constrained_thresholds(
    probs: np.ndarray,
    targets: np.ndarray,
    labels: list[str],
    min_threshold: float = 0.35,
    max_threshold: float = 0.78,
    min_support: int = 8,
    default_rare_threshold: float = 0.48,
) -> dict[str, float]:
    """Tối ưu F1 trên tập dev với ràng buộc miền ngưỡng để không giết chết lớp hiếm."""
    calibrated: dict[str, float] = {}
    grid = np.linspace(min_threshold, max_threshold, 44)

    for i, label in enumerate(labels):
        y_true = targets[:, i]
        support = int(y_true.sum())

        # Quy tắc nghiệp vụ: Spam_Noise__POS không bao giờ được kích hoạt dễ dàng
        if label == "Spam_Noise__POS":
            calibrated[label] = 0.85
            continue

        if support < min_support:
            calibrated[label] = default_rare_threshold
            continue

        y_prob = probs[:, i]
        best_f1 = -1.0
        best_t = 0.55

        for t in grid:
            y_pred = (y_prob >= t).astype(np.float32)
            tp = float((y_pred * y_true).sum())
            fp = float((y_pred * (1.0 - y_true)).sum())
            fn = float(((1.0 - y_pred) * y_true).sum())
            denom = 2.0 * tp + fp + fn
            f1 = (2.0 * tp / denom) if denom > 0 else 0.0
            if f1 > best_f1:
                best_f1 = f1
                best_t = float(t)

        calibrated[label] = round(best_t, 4)

    return calibrated


def evaluate_multilabel_macro_f1(
    probs: np.ndarray,
    targets: np.ndarray,
    thresholds: list[float],
) -> tuple[float, float]:
    """Trả về (micro_f1, macro_f1) trên các lớp có support > 0."""
    preds = np.zeros_like(probs, dtype=np.float32)
    for i, t in enumerate(thresholds):
        preds[:, i] = (probs[:, i] >= t).astype(np.float32)

    tp_total = float((preds * targets).sum())
    fp_total = float((preds * (1.0 - targets)).sum())
    fn_total = float(((1.0 - preds) * targets).sum())
    micro_f1 = (2.0 * tp_total / (2.0 * tp_total + fp_total + fn_total)) if (2.0 * tp_total + fp_total + fn_total) > 0 else 0.0

    per_f1 = []
    for i in range(targets.shape[1]):
        if targets[:, i].sum() == 0:
            continue
        tp = float((preds[:, i] * targets[:, i]).sum())
        fp = float((preds[:, i] * (1.0 - targets[:, i])).sum())
        fn = float(((1.0 - preds[:, i]) * targets[:, i]).sum())
        d = 2.0 * tp + fp + fn
        per_f1.append((2.0 * tp / d) if d > 0 else 0.0)

    macro_f1 = float(np.mean(per_f1)) if per_f1 else 0.0
    return round(micro_f1, 4), round(macro_f1, 4)


# ---------------------------------------------------------------------------
# 4. Training Entrypoint
# ---------------------------------------------------------------------------

def train(args: argparse.Namespace) -> None:
    random.seed(args.seed)
    np.random.seed(args.seed)
    torch.manual_seed(args.seed)

    base_dir = Path(args.base_model_dir)
    out_dir = Path(args.output_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    label_config = load_json(base_dir / "label_config.json")
    model_name = label_config.get("model_name", "uitnlp/visobert")
    max_length = int(label_config.get("max_length", 256))

    tokenizer_dir = base_dir / "tokenizer"
    tokenizer = AutoTokenizer.from_pretrained(str(tokenizer_dir if tokenizer_dir.exists() else model_name))

    train_rows = load_jsonl(Path(args.train_jsonl))
    if args.feedback_jsonl and Path(args.feedback_jsonl).exists():
        fb_rows = load_jsonl(Path(args.feedback_jsonl))
        print(f"[INFO] Merging {len(fb_rows)} Human-in-the-Loop feedback samples into training set.")
        train_rows.extend(fb_rows)

    dev_rows = load_jsonl(Path(args.dev_jsonl))

    train_ds = AbsaJsonlDataset(train_rows, label_config, tokenizer, max_length=max_length)
    dev_ds = AbsaJsonlDataset(dev_rows, label_config, tokenizer, max_length=max_length)

    sampler_weights = train_ds.build_rare_class_sampler_weights()
    sampler = WeightedRandomSampler(sampler_weights, num_samples=len(train_ds), replacement=True)

    train_loader = DataLoader(train_ds, batch_size=args.batch_size, sampler=sampler)
    dev_loader = DataLoader(dev_ds, batch_size=args.batch_size, shuffle=False)

    device = torch.device("cuda" if torch.cuda.is_available() and not args.cpu else "cpu")
    print(f"[INFO] Training ViSoBERT-ABSA v9 (Balanced ASL + Focal) on {device} | train={len(train_ds)}, dev={len(dev_ds)}")

    model = MultiTaskABSA(model_name, label_config).to(device)
    pt_ckpt = base_dir / "best_model.pt"
    if pt_ckpt.exists():
        print(f"[INFO] Warm-starting weights from {pt_ckpt}")
        state = torch.load(pt_ckpt, map_location=device, weights_only=True)
        model.load_state_dict(state, strict=False)

    macro_loss_fn = AsymmetricMultiLabelLoss(
        gamma_neg=3.0, gamma_pos=1.0,
        pos_weight=compute_effective_pos_weights(train_ds.macro_mat, max_weight=6.0).to(device),
    )
    micro_loss_fn = AsymmetricMultiLabelLoss(
        gamma_neg=4.0, gamma_pos=1.0,
        pos_weight=compute_effective_pos_weights(train_ds.micro_mat, max_weight=10.0).to(device),
    )
    ms_loss_fn = AsymmetricMultiLabelLoss(
        gamma_neg=4.0, gamma_pos=1.0,
        pos_weight=compute_effective_pos_weights(train_ds.ms_mat, max_weight=12.0).to(device),
    )
    overall_loss_fn = ClassBalancedFocalCrossEntropy(
        class_weights=compute_overall_class_weights(train_ds.overall_ids, len(label_config["overalls"])).to(device),
        gamma=2.0,
    )

    optimizer = torch.optim.AdamW(model.parameters(), lr=args.lr, weight_decay=0.01)
    total_steps = len(train_loader) * args.epochs
    scheduler = get_cosine_schedule_with_warmup(optimizer, int(0.1 * total_steps), total_steps)

    best_score = -1.0
    best_thresholds: dict[str, dict[str, float]] = {}

    for epoch in range(1, args.epochs + 1):
        model.train()
        running_loss = 0.0
        for batch in train_loader:
            optimizer.zero_grad()
            input_ids = batch["input_ids"].to(device)
            attention_mask = batch["attention_mask"].to(device)

            outputs = model(input_ids=input_ids, attention_mask=attention_mask)
            loss = (
                1.0 * macro_loss_fn(outputs["macro"], batch["macro"].to(device))
                + 1.0 * micro_loss_fn(outputs["micro"], batch["micro"].to(device))
                + 1.5 * ms_loss_fn(outputs["micro_sentiment"], batch["micro_sentiment"].to(device))
                + 1.0 * overall_loss_fn(outputs["overall"], batch["overall"].to(device))
            )
            loss.backward()
            torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
            optimizer.step()
            scheduler.step()
            running_loss += float(loss.item())

        # Evaluate & calibrate thresholds on dev
        model.eval()
        all_macro_p, all_micro_p, all_ms_p = [], [], []
        with torch.no_grad():
            for batch in dev_loader:
                out = model(
                    input_ids=batch["input_ids"].to(device),
                    attention_mask=batch["attention_mask"].to(device),
                )
                all_macro_p.append(torch.sigmoid(out["macro"]).cpu().numpy())
                all_micro_p.append(torch.sigmoid(out["micro"]).cpu().numpy())
                all_ms_p.append(torch.sigmoid(out["micro_sentiment"]).cpu().numpy())

        macro_p = np.vstack(all_macro_p)
        micro_p = np.vstack(all_micro_p)
        ms_p = np.vstack(all_ms_p)

        t_macro = calibrate_constrained_thresholds(macro_p, dev_ds.macro_mat, label_config["macros"])
        t_micro = calibrate_constrained_thresholds(micro_p, dev_ds.micro_mat, label_config["micros"])
        t_ms = calibrate_constrained_thresholds(ms_p, dev_ds.ms_mat, label_config["micro_sentiments"])

        ms_micro_f1, ms_macro_f1 = evaluate_multilabel_macro_f1(
            ms_p, dev_ds.ms_mat, [t_ms[k] for k in label_config["micro_sentiments"]]
        )
        micro_micro_f1, micro_macro_f1 = evaluate_multilabel_macro_f1(
            micro_p, dev_ds.micro_mat, [t_micro[k] for k in label_config["micros"]]
        )

        # Chọn checkpoint tốt nhất ưu tiên Micro-Sentiment Macro-F1 + Micro Aspect Macro-F1 (trị HC-03)
        composite = 0.6 * ms_macro_f1 + 0.4 * micro_macro_f1
        print(
            f"[Epoch {epoch}/{args.epochs}] loss={running_loss / max(len(train_loader), 1):.4f} | "
            f"micro_macroF1={micro_macro_f1:.4f} | ms_microF1={ms_micro_f1:.4f} | ms_macroF1={ms_macro_f1:.4f}"
        )

        if composite > best_score:
            best_score = composite
            best_thresholds = {"macro": t_macro, "micro": t_micro, "micro_sentiment": t_ms}
            torch.save(model.state_dict(), out_dir / "best_model.pt")
            (out_dir / "label_config.json").write_text(
                json.dumps(label_config, ensure_ascii=False, indent=2), encoding="utf-8"
            )
            (out_dir / "thresholds.json").write_text(
                json.dumps(best_thresholds, ensure_ascii=False, indent=2), encoding="utf-8"
            )
            tokenizer.save_pretrained(str(out_dir / "tokenizer"))
            print(f"[OK] Saved improved checkpoint (composite={composite:.4f}) -> {out_dir}")

    if args.export_onnx:
        from export_onnx import export_onnx  # noqa: E402

        onnx_path = export_onnx(out_dir)
        if args.quantize_int8:
            from onnxruntime.quantization import QuantType, quantize_dynamic  # type: ignore

            q_path = out_dir / "best_model.int8.onnx"
            quantize_dynamic(str(onnx_path), str(q_path), weight_type=QuantType.QInt8)
            print(f"[OK] Exported quantized INT8 ONNX -> {q_path}")


def parse_args() -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Train balanced HIGEN-ABSA v9 model (HC-03 fix)")
    p.add_argument("--train-jsonl", required=True, help="Path to training JSONL dataset")
    p.add_argument("--dev-jsonl", required=True, help="Path to validation JSONL dataset")
    p.add_argument("--feedback-jsonl", default=None, help="Optional JSONL exported from /api/v1/inference/feedback/export-jsonl")
    p.add_argument("--base-model-dir", default="models/visobert_absa_v8")
    p.add_argument("--output-dir", default="models/visobert_absa_v9")
    p.add_argument("--epochs", type=int, default=5)
    p.add_argument("--batch-size", type=int, default=16)
    p.add_argument("--lr", type=float, default=2e-5)
    p.add_argument("--seed", type=int, default=42)
    p.add_argument("--cpu", action="store_true")
    p.add_argument("--export-onnx", action="store_true")
    p.add_argument("--quantize-int8", action="store_true")
    return p.parse_args()


if __name__ == "__main__":
    train(parse_args())
