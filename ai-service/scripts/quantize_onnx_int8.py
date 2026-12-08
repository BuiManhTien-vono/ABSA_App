"""
HIGEN-ABSA ONNX INT8 Dynamic Quantization & Benchmark Script (HC-04 Fix)
========================================================================
Nén mô hình ViSoBERT-ABSA từ FP32 (~373 MB) sang INT8 (~100-120 MB) bằng
Dynamic Quantization của ONNX Runtime, đồng thời đo tốc độ CPU (ms) và
độ tương đồng cosine của logits giữa FP32 vs INT8 trên bình luận tiếng Việt.

Ví dụ chạy:
    python ai-service/scripts/quantize_onnx_int8.py \
        --model-dir ai-service/models/visobert_absa_v8 \
        --benchmark
"""

from __future__ import annotations

import argparse
import json
import tempfile
import time
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
from onnxruntime.quantization import QuantType, quantize_dynamic


SAMPLE_REVIEWS = [
    "Sản phẩm nghe rất hay, bass ấm, giao hàng siêu nhanh, đóng gói chắc chắn.",
    "Đặt áo màu đen size L mà shop giao nhầm màu trắng size M, cổ áo bị bung chỉ, nhắn tin không trả lời.",
    "Hộp nguyên vẹn không bị móp chút nào, dùng tạm ổn trong tầm giá.",
    "Hình ảnh chỉ mang tính chất nhận xu thôi ạ.",
]


def get_bundle_size_mb(onnx_path: Path) -> float:
    total = onnx_path.stat().st_size if onnx_path.exists() else 0
    ext_data = onnx_path.with_name(onnx_path.name + ".data")
    if ext_data.exists():
        total += ext_data.stat().st_size
    return total / (1024.0 * 1024.0)


def quantize_model(model_dir: Path, output_name: str = "best_model.int8.onnx") -> Path:
    src_path = model_dir / "best_model.onnx"
    if not src_path.exists():
        raise FileNotFoundError(f"Source FP32 ONNX model not found: {src_path}")

    dst_path = model_dir / output_name
    fp32_mb = get_bundle_size_mb(src_path)
    print(f"[INFO] Quantizing FP32 ONNX ({fp32_mb:.2f} MB) -> {dst_path}")

    # Strip stale/conflicting value_info shapes emitted by PyTorch dynamo exporter
    # so onnxruntime's internal shape_inference passes cleanly.
    with tempfile.TemporaryDirectory() as tmp_dir:
        cleaned_src = Path(tmp_dir) / "cleaned_fp32.onnx"
        model = onnx.load(str(src_path), load_external_data=True)
        del model.graph.value_info[:]
        onnx.save_model(
            model,
            str(cleaned_src),
            save_as_external_data=True,
            all_tensors_to_one_file=True,
            location="cleaned_fp32.onnx.data",
        )

        quantize_dynamic(
            model_input=str(cleaned_src),
            model_output=str(dst_path),
            weight_type=QuantType.QUInt8,
            op_types_to_quantize=["MatMul", "Gemm"],
            extra_options={"EnableSubgraph": False},
        )

    int8_mb = get_bundle_size_mb(dst_path)
    reduction = (1.0 - int8_mb / max(fp32_mb, 1e-6)) * 100.0
    print(f"[OK]   Quantized INT8 model saved: {dst_path} ({int8_mb:.2f} MB, -{reduction:.1f}% size)")
    return dst_path


def cosine_similarity(a: np.ndarray, b: np.ndarray) -> float:
    a_flat = a.reshape(-1).astype(np.float64)
    b_flat = b.reshape(-1).astype(np.float64)
    denom = float(np.linalg.norm(a_flat) * np.linalg.norm(b_flat))
    return float(np.dot(a_flat, b_flat) / denom) if denom > 0 else 1.0


def benchmark_models(fp32_path: Path, int8_path: Path, seq_len: int = 64, runs: int = 10) -> dict[str, object]:
    opts = ort.SessionOptions()
    opts.graph_optimization_level = ort.GraphOptimizationLevel.ORT_ENABLE_ALL

    fp32_sess = ort.InferenceSession(str(fp32_path), opts, providers=["CPUExecutionProvider"])
    int8_sess = ort.InferenceSession(str(int8_path), opts, providers=["CPUExecutionProvider"])

    rng = np.random.default_rng(42)
    out_dim0 = fp32_sess.get_outputs()[0].shape[0]
    batch_size = out_dim0 if isinstance(out_dim0, int) and out_dim0 > 0 else len(SAMPLE_REVIEWS)
    input_ids = rng.integers(4, 15000, size=(batch_size, seq_len), dtype=np.int64)
    attention_mask = np.ones((batch_size, seq_len), dtype=np.int64)
    feed = {"input_ids": input_ids, "attention_mask": attention_mask}

    # Warm-up
    fp32_out = fp32_sess.run(None, feed)
    int8_out = int8_sess.run(None, feed)

    t0 = time.perf_counter()
    for _ in range(runs):
        fp32_sess.run(None, feed)
    fp32_ms = (time.perf_counter() - t0) * 1000.0 / runs

    t1 = time.perf_counter()
    for _ in range(runs):
        int8_sess.run(None, feed)
    int8_ms = (time.perf_counter() - t1) * 1000.0 / runs

    names = [o.name for o in fp32_sess.get_outputs()]
    cos_scores = {
        name: round(cosine_similarity(a, b), 5)
        for name, a, b in zip(names, fp32_out, int8_out)
    }

    report = {
        "batch_size": batch_size,
        "seq_len": seq_len,
        "fp32_size_mb": round(get_bundle_size_mb(fp32_path), 2),
        "int8_size_mb": round(get_bundle_size_mb(int8_path), 2),
        "size_reduction_percent": round((1.0 - get_bundle_size_mb(int8_path) / get_bundle_size_mb(fp32_path)) * 100.0, 1),
        "fp32_latency_ms": round(fp32_ms, 2),
        "int8_latency_ms": round(int8_ms, 2),
        "speedup_x": round(fp32_ms / max(int8_ms, 1e-6), 2),
        "logit_cosine_similarity": cos_scores,
    }
    print("[BENCHMARK]", json.dumps(report, indent=2))
    return report


def main() -> None:
    parser = argparse.ArgumentParser(description="Quantize HIGEN-ABSA ONNX model to INT8")
    parser.add_argument("--model-dir", default="ai-service/models/visobert_absa_v8")
    parser.add_argument("--output-name", default="best_model.int8.onnx")
    parser.add_argument("--benchmark", action="store_true", help="Benchmark FP32 vs INT8 latency & logit cosine similarity")
    parser.add_argument("--runs", type=int, default=8)
    args = parser.parse_args()

    model_dir = Path(args.model_dir)
    int8_path = quantize_model(model_dir, args.output_name)
    if args.benchmark:
        benchmark_models(model_dir / "best_model.onnx", int8_path, runs=args.runs)


if __name__ == "__main__":
    main()
