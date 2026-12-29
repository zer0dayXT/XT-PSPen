"""Visualize numeric frame-change and timing measurements without any game imagery."""

import csv
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from matplotlib.patches import Patch

root = Path("artifacts/sweeps")
with (root / "passes.csv").open() as file:
    passes = list(csv.DictReader(file))

fig, axes = plt.subplots(4, 1, figsize=(12, 6.7))
fig.subplots_adjust(top=0.8, bottom=0.14, left=0.21, right=0.97, hspace=0.58)
navy, blue, teal, dim = "#172F45", "#495DB9", "#00796C", "#45596D"
colors = {"down": teal, "up": blue}
fig.text(0.032, 0.932, "Sol   /   Vertical camera sweeps", weight="bold", color=navy, fontsize=19)
fig.text(
    0.032,
    0.88,
    "Each row uses the clip’s own time scale. Colored bars show camera direction. Gaps separate sweeps.",
    color=dim,
    fontsize=11,
)
labels = ["Overhead · wide", "Overhead · close", "Steep · wide", "Steep · close"]
for ax, label, key in zip(axes, labels, sorted({p["clip"] for p in passes})):
    data = np.loadtxt(root / (key + ".csv"), skiprows=1, delimiter=",")
    t, area = data[:, 1], data[:, 3]
    for row in passes:
        if row["clip"] == key:
            ax.axvspan(
                float(row["start_s"]),
                float(row["end_s"]),
                0,
                0.24,
                color=colors[row["image_motion"]],
                lw=0,
            )
    ax.fill_between(
        t, 0.28, 0.28 + 0.72 * np.log1p(area) / np.log1p(area.max()), lw=0, color="#687D93"
    )
    ax.set_xlim(0, t[-1])
    ax.set_ylim(0, 1)
    ax.set_yticks([])
    ax.tick_params(axis="x", colors=dim, labelsize=9, length=3)
    for edge, spine in ax.spines.items():
        spine.set_visible(edge == "bottom")
        spine.set_color("#CCD5DF")
    ax.text(-0.23, 0.62, label, weight="bold", color=navy, fontsize=12, transform=ax.transAxes)
    ax.text(
        -0.23,
        0.21,
        key + "   /   " + f"{t[-1]:.1f} s",
        fontsize=10,
        color=dim,
        transform=ax.transAxes,
    )

fig.legend(
    handles=[
        Patch(color=teal, label="Camera up"),
        Patch(color=blue, label="Camera down"),
        Patch(color="#687D93", label="Frame change, log scale"),
    ],
    loc="lower left",
    bbox_to_anchor=(0.026, 0.016),
    ncol=3,
    frameon=False,
    labelcolor=dim,
)
fig.text(0.97, 0.056, "Elapsed seconds", ha="right", fontsize=10, color=dim)
fig.savefig(root / "timing.png", dpi=125)
