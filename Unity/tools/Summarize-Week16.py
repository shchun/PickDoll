"""Publish only anonymous measurement fields from a local Week16 device soak."""
import argparse
import csv
import json
import re
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

parser = argparse.ArgumentParser()
parser.add_argument("input", type=Path, help="Builds/Week16/Device/Soak")
parser.add_argument("output", type=Path, help="docs/android/media/week-16")
args = parser.parse_args()
raw = json.loads((args.input / "soak.json").read_text(encoding="utf-8-sig"))
rows = list(csv.DictReader((args.input / "current.csv").open(encoding="utf-8-sig")))
if raw["version"] != "0.16.0" or raw["elapsedSeconds"] < 1800:
    raise SystemExit("Expected a complete real-time Week16 30-minute run")
if not rows:
    raise SystemExit("Missing samples")
args.output.mkdir(parents=True, exist_ok=True)
safe = {key: raw[key] for key in (
    "status", "version", "elapsedSeconds", "attempts", "completedCycles", "timeouts", "collected", "performance"
)}
lines = set()
for file in args.input.glob("joints-*.log"):
    lines.update(file.read_text(encoding="utf-8-sig").splitlines())
starts = sorted(line for line in lines if "event=soak_start " in line)
if starts:
    session = re.search(r"session=(\w+)", starts[-1])[1]
    session_lines = [line for line in lines if "session=" + session + " " in line]
    elapsed = [float(re.search(r"elapsed=([\d.]+)", line)[1]) for line in session_lines]
    safe["jointDiagnostics"] = {
        "firstElapsedSeconds": min(elapsed), "lastElapsedSeconds": max(elapsed),
        "records": len(session_lines),
        "largeProjectionEvents": sum("event=anchor_projection " in line for line in session_lines),
        "jointAnomalyEvents": sum("event=joint_anomaly " in line for line in session_lines),
    }
# No test path, actual collection, device address, timestamps, or logcat are published.
(args.output / "tablet-summary.json").write_text(json.dumps(safe, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
fields = [name for name in rows[0] if name != "utc"]
with (args.output / "tablet-samples.csv").open("w", newline="", encoding="utf-8") as f:
    writer = csv.DictWriter(f, fieldnames=fields)
    writer.writeheader()
    writer.writerows({key: row[key] for key in fields} for row in rows)
x = [float(row["active_seconds"]) / 60 for row in rows]
fps, last_frames, last_seconds = [], 0, 0
for row in rows:
    frames, seconds = int(row["frames"]), float(row["active_seconds"])
    # CSV elapsed time has 0.1s resolution. Do not turn a final 1-frame flush into a false FPS dip.
    fps.append((frames - last_frames) / (seconds - last_seconds) if seconds - last_seconds >= 5 else float("nan"))
    last_frames, last_seconds = frames, seconds
plt.rcParams.update({"font.family": "DejaVu Sans", "font.size": 10, "axes.spines.top": False, "axes.spines.right": False})
fig, axes = plt.subplots(2, 2, figsize=(11, 6.6), layout="constrained")
fig.patch.set_facecolor("#f7f3f5")
plots = [
    (fps, "Interval frame rate", "FPS", "#97375d"),
    ([float(r["unity_allocated_mb"]) for r in rows], "Unity allocated memory (sampled)", "MiB", "#5a6297"),
    ([float(r["battery_c"]) for r in rows], "Battery temperature (not CPU)", "Celsius", "#ae6d25"),
    ([float(r["max_anchor_error_mm"]) for r in rows], "Cumulative max joint error (after correction)", "mm", "#348277"),
]
for ax, (y, title, label, color) in zip(axes.flat, plots):
    ax.plot(x, y, color=color, linewidth=1.7)
    ax.set(title=title, xlabel="Foreground measurement minutes", ylabel=label)
    ax.grid(alpha=.2)
axes[0, 0].axhline(60, color="#777777", linestyle="--", linewidth=.8)
axes[0, 0].set_ylim(0, max(70, max(fps) + 3))
axes[0, 1].set_ylim(0, max(float(r["unity_allocated_mb"]) for r in rows) * 1.2)
axes[1, 1].axhline(15, color="#777777", linestyle="--", linewidth=.8)
axes[1, 1].set_ylim(0, max(16, max(float(r["max_anchor_error_mm"]) for r in rows) + 1))
fig.suptitle("PickDoll 0.16.0 | SM-X820 | 30-minute real-time soak", fontsize=14, color="#302733")
fig.savefig(args.output / "tablet-performance.png", dpi=160)
plt.close(fig)
print(json.dumps(safe, ensure_ascii=False, indent=2))
