"""Draws the results figures from the slope tables written by analyze.py.

Usage (from analysis/):  uv run python figures.py ../results
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import pandas as pd  # noqa: E402

HERE = Path(__file__).parent
HORIZONS = ["30d", "7d", "1d", "1h"]
SERIES = ["#2a78d6", "#eb6834", "#1baf7a", "#eda100", "#e87ba4"]  # fixed categorical order
INK, MUTED, GRID = "#1f1f1e", "#6b6a64", "#e4e3dd"

EXPERIMENTS = [
    (
        "1. Market makers",
        [
            ("makers_1", "1"),
            ("makers_2", "2"),
            ("baseline", "3 (baseline)"),
            ("makers_5", "5"),
            ("makers_10", "10"),
        ],
    ),
    ("2. Tick size", [("baseline", "1¢ (baseline)"), ("tick_0.1", "0.1¢")]),
    ("3. Fees", [("baseline", "on (baseline)"), ("fees_off", "off")]),
    (
        "4. Longshot-preferring noise traders",
        [
            ("baseline", "0% (baseline)"),
            ("longshot_10", "10%"),
            ("longshot_25", "25%"),
            ("longshot_50", "50%"),
        ],
    ),
]


def style(ax: plt.Axes) -> None:
    for side in ("top", "right"):
        ax.spines[side].set_visible(False)
    for side in ("left", "bottom"):
        ax.spines[side].set_color(MUTED)
    ax.tick_params(colors=MUTED, labelcolor=INK)
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    ax.set_axisbelow(True)
    ax.axhline(1.0, color=MUTED, linewidth=1, linestyle=":")


def slopes_by_horizon(results: Path, real: dict) -> None:
    slopes = pd.read_csv(results / "slopes_by_horizon.csv").set_index(["config", "horizon"])
    fig, axes = plt.subplots(2, 2, figsize=(12, 9.5))
    x = range(len(HORIZONS))
    for ax, (title, configs) in zip(axes.flat, EXPERIMENTS, strict=True):
        style(ax)
        r = real["horizon"]
        ax.errorbar(
            x,
            [r[h]["b"] for h in HORIZONS],
            yerr=[
                [r[h]["b"] - r[h]["b_low"] for h in HORIZONS],
                [r[h]["b_high"] - r[h]["b"] for h in HORIZONS],
            ],
            color=INK,
            linewidth=2,
            marker="s",
            markersize=7,
            capsize=3,
            label="Real Kalshi",
        )
        n = len(configs)
        for i, (config, label) in enumerate(configs):
            if (config, HORIZONS[0]) not in slopes.index:
                continue
            g = slopes.loc[config].reindex(HORIZONS)
            offset = (i - (n - 1) / 2) * 0.08
            ax.errorbar(
                [v + offset for v in x],
                g["b"],
                yerr=[g["b"] - g["b_low"], g["b_high"] - g["b"]],
                color=SERIES[i],
                linewidth=2,
                marker="o",
                markersize=6,
                capsize=2,
                label=label,
            )
        ax.set_title(title, loc="left", color=INK, fontsize=11)
        ax.set_xticks(list(x), [f"{h} before close" for h in HORIZONS])
        ax.legend(
            frameon=False, fontsize=8, labelcolor=INK, loc="upper center", bbox_to_anchor=(0.5, -0.1), ncol=3
        )
        if "Longshot" not in title:
            ax.set_ylim(0.5, 1.4)  # the longshot panel keeps its own, much wider, scale
    for ax in axes.flat:
        ax.set_ylabel("Calibration slope b (95% CI)", color=INK)
    fig.suptitle(
        "Simulated vs real calibration slopes (b = 1 is calibrated; b > 1 overprices longshots)",
        x=0.01,
        ha="left",
        color=INK,
        fontsize=12,
    )
    fig.tight_layout()
    fig.savefig(results / "figures" / "slopes_by_experiment.png", dpi=150)


def slopes_by_tercile(results: Path, real: dict) -> None:
    terciles = pd.read_csv(results / "slopes_by_volume_tercile.csv")
    levels = ["Low", "Mid", "High"]
    fig, ax = plt.subplots(figsize=(7, 4.5))
    style(ax)
    x = range(3)
    t = real["volume_tercile_1d"]
    ax.errorbar(
        x,
        [t[k]["b"] for k in levels],
        yerr=[[t[k]["b"] - t[k]["b_low"] for k in levels], [t[k]["b_high"] - t[k]["b"] for k in levels]],
        color=INK,
        linewidth=2,
        marker="s",
        markersize=7,
        capsize=3,
        label="Real Kalshi",
    )
    g = terciles[terciles["config"] == "baseline"].set_index("volume_tercile").reindex(levels)
    ax.errorbar(
        [v + 0.08 for v in x],
        g["b"],
        yerr=[g["b"] - g["b_low"], g["b_high"] - g["b"]],
        color=SERIES[0],
        linewidth=2,
        marker="o",
        markersize=6,
        capsize=2,
        label="Simulated baseline",
    )
    ax.set_xticks(list(x), ["Least traded third", "Middle third", "Most traded third"])
    ax.set_ylabel("Calibration slope b at 1 day (95% CI)", color=INK)
    ax.legend(frameon=False, fontsize=9, labelcolor=INK)
    ax.set_title("Slope by lifetime volume, 1 day before close", loc="left", color=INK, fontsize=11)
    fig.tight_layout()
    fig.savefig(results / "figures" / "slopes_by_volume_tercile.png", dpi=150)


def main(results: Path) -> None:
    (results / "figures").mkdir(exist_ok=True)
    real = json.loads((HERE / "real_kalshi.json").read_text())
    slopes_by_horizon(results, real)
    slopes_by_tercile(results, real)
    print(f"wrote figures to {results / 'figures'}")


if __name__ == "__main__":
    main(Path(sys.argv[1] if len(sys.argv) > 1 else "../results"))
