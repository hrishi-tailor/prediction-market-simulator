"""Fits the calibration study's regression to simulated markets and compares with real Kalshi.

For every results/<config>/markets.csv this fits

    P(Yes) = sigmoid(a + b * logit(price))

at each horizon with pmcal.models.calibration_fit, the function the study used, so the
simulated and real slopes are computed identically. The price is the bid/ask midpoint, and
observations with a missing side or a spread over 10c are dropped, as in the study
(pmcal.dataset.MAX_SPREAD). Each market is its own event, so clustering by event is the
same as heteroskedasticity-robust standard errors.

Usage (from analysis/):  uv run python analyze.py ../results
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

import numpy as np
import pandas as pd
from pmcal import metrics, models
from pmcal.dataset import MAX_SPREAD

HERE = Path(__file__).parent
HORIZONS = ["30d", "7d", "1d", "1h"]
HEADLINE = "1d"
FIT_COLUMNS = ["n", "a", "b", "b_low", "b_high", "p_b1"]


def load_markets(path: Path) -> pd.DataFrame:
    """Reads a simulator markets.csv and names columns the way pmcal expects."""
    df = pd.read_csv(path)
    return df.assign(
        event_id=df["market_id"],
        platform=df["config"],  # volume terciles are computed within each "platform"
        volume=df["volume_total"],
    )


def usable(df: pd.DataFrame) -> pd.DataFrame:
    """Drops observations without a two-sided quote, or with a spread wider than the study allowed."""
    return df[df["price"].notna() & (df["spread"] <= MAX_SPREAD + 1e-9)]


def fit(df: pd.DataFrame) -> dict[str, float]:
    result = models.calibration_fit(df)
    return {key: result[key] for key in FIT_COLUMNS}


def horizon_fits(df: pd.DataFrame) -> pd.DataFrame:
    """Slope at each horizon, on all usable prices and on 5-95c prices (as the study did)."""
    rows = []
    kept = usable(df)
    for horizon in HORIZONS:
        everything = df[df["horizon"] == horizon]
        g = kept[kept["horizon"] == horizon]
        if g.empty:
            continue
        rows.append(
            {
                "config": df["config"].iloc[0],
                "horizon": horizon,
                "usable_share": len(g) / len(everything),
                **fit(g),
                **{f"mid_{k}": v for k, v in fit(g[g["price"].between(0.05, 0.95)]).items()},
            }
        )
    return pd.DataFrame(rows)


def tercile_fits(df: pd.DataFrame) -> pd.DataFrame:
    """Slope by lifetime-volume tercile at the 1-day horizon, as in the study."""
    df = df.assign(volume_tercile=models.volume_terciles(df))
    head = usable(df)
    head = head[head["horizon"] == HEADLINE]
    out = models.slopes_by(head, "volume_tercile")
    out.insert(0, "config", df["config"].iloc[0])
    return out[["config", "volume_tercile", "events", *FIT_COLUMNS]]


def differences_from_baseline(horizons: pd.DataFrame) -> pd.DataFrame:
    """Each config's slope minus the baseline's, with a 95% CI.

    Configurations use different seeds, so their estimates are independent and the standard
    error of the difference is sqrt(se1^2 + se2^2), each se recovered from its 95% CI.
    """
    z = 1.959964
    se = (horizons["b_high"] - horizons["b_low"]) / (2 * z)
    h = horizons.assign(se=se).set_index(["config", "horizon"])
    if "baseline" not in h.index.get_level_values("config"):
        return pd.DataFrame()
    base = h.loc["baseline"]
    rows = []
    for (config, horizon), row in h.iterrows():
        if config == "baseline" or horizon not in base.index:
            continue
        diff = row["b"] - base.loc[horizon, "b"]
        se_diff = float(np.hypot(row["se"], base.loc[horizon, "se"]))
        rows.append(
            {
                "config": config,
                "horizon": horizon,
                "diff": diff,
                "diff_low": diff - z * se_diff,
                "diff_high": diff + z * se_diff,
            }
        )
    return pd.DataFrame(rows)


def reliability(df: pd.DataFrame) -> pd.DataFrame:
    """Realised Yes frequency by price bucket at each horizon (the study's buckets and function)."""
    kept = usable(df)
    frames = []
    for horizon in HORIZONS:
        g = kept[kept["horizon"] == horizon]
        if g.empty:
            continue
        table = metrics.reliability_table(g)
        table.insert(0, "horizon", horizon)
        table.insert(0, "config", df["config"].iloc[0])
        frames.append(
            table[
                [
                    "config",
                    "horizon",
                    "bin_low",
                    "bin_high",
                    "n",
                    "mean_price",
                    "freq",
                    "ci_low",
                    "ci_high",
                    "gap",
                ]
            ]
        )
    return pd.concat(frames, ignore_index=True)


def price_tracking(df: pd.DataFrame) -> pd.DataFrame:
    """How prices relate to the true probability (known only in simulation), at each horizon.

    Per true-probability bucket: mean and standard deviation of the price, and the Yes rate.
    Also the correlation of price with the true probability across all markets.
    """
    kept = usable(df)
    buckets = pd.cut(kept["true_p"], [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1.0])
    out = (
        kept.groupby(["horizon", buckets], observed=True)
        .agg(
            n=("price", "size"),
            mean_price=("price", "mean"),
            sd_price=("price", "std"),
            yes_rate=("outcome", "mean"),
        )
        .reset_index()
        .rename(columns={"true_p": "true_p_bucket"})
    )
    corr = kept.groupby("horizon")[["price", "true_p"]].corr().xs("price", level=1)["true_p"]
    out["corr_price_true_p"] = out["horizon"].map(corr)
    out.insert(0, "config", df["config"].iloc[0])
    return out


def fmt(b: float, low: float, high: float) -> str:
    return f"{b:.2f} ({low:.2f}–{high:.2f})"


def real_row(real: dict, keys: list[str]) -> str:
    cells = [fmt(real[k]["b"], real[k]["b_low"], real[k]["b_high"]) for k in keys]
    return "| **Real Kalshi** | " + " | ".join(cells) + " |"


def report(horizons: pd.DataFrame, terciles: pd.DataFrame, real: dict) -> str:
    lines = [
        "# Calibration slopes: simulation vs real Kalshi",
        "",
        "Slope b from P(Yes) = sigmoid(a + b·logit(price)), with 95% CIs, fitted by "
        "`pmcal.models.calibration_fit`. b = 1 is calibrated; b > 1 means longshots are overpriced.",
        "",
        "## By horizon",
        "",
        "| Config | " + " | ".join(HORIZONS) + " |",
        "|---|" + "---|" * len(HORIZONS),
    ]
    r = real["horizon"]
    lines.append(real_row(r, HORIZONS))
    for config, g in horizons.groupby("config", sort=False):
        cells = {row.horizon: fmt(row.b, row.b_low, row.b_high) for row in g.itertuples()}
        lines.append(f"| {config} | " + " | ".join(cells.get(h, "–") for h in HORIZONS) + " |")

    m = real["mid_5_95_1d"]
    lines += [
        "",
        "## 1 day, all prices vs 5–95¢ only",
        "",
        "| Config | All prices | 5–95¢ |",
        "|---|---|---|",
        f"| **Real Kalshi** | {fmt(r['1d']['b'], r['1d']['b_low'], r['1d']['b_high'])} | "
        f"{fmt(m['b'], m['b_low'], m['b_high'])} |",
    ]
    for row in horizons[horizons["horizon"] == HEADLINE].itertuples():
        lines.append(
            f"| {row.config} | {fmt(row.b, row.b_low, row.b_high)} | "
            f"{fmt(row.mid_b, row.mid_b_low, row.mid_b_high)} |"
        )

    t = real["volume_tercile_1d"]
    lines += [
        "",
        "## 1 day, by lifetime-volume tercile",
        "",
        "| Config | Low | Mid | High |",
        "|---|---|---|---|",
        real_row(t, ["Low", "Mid", "High"]),
    ]
    for config, g in terciles.groupby("config", sort=False):
        cells = {str(row.volume_tercile): fmt(row.b, row.b_low, row.b_high) for row in g.itertuples()}
        lines.append(f"| {config} | " + " | ".join(cells.get(k, "–") for k in ("Low", "Mid", "High")) + " |")

    diffs = differences_from_baseline(horizons)
    if not diffs.empty:
        lines += [
            "",
            "## Change in slope from the baseline (config − baseline, 95% CI)",
            "",
            "| Config | " + " | ".join(HORIZONS) + " |",
            "|---|" + "---|" * len(HORIZONS),
        ]
        for config, g in diffs.groupby("config", sort=False):
            cells = {
                row.horizon: f"{row.diff:+.2f} ({row.diff_low:+.2f} to {row.diff_high:+.2f})"
                for row in g.itertuples()
            }
            lines.append(f"| {config} | " + " | ".join(cells.get(h, "–") for h in HORIZONS) + " |")

    lines += ["", f"Real Kalshi numbers: {real['source']}", ""]
    return "\n".join(lines)


def main(results_dir: Path) -> None:
    paths = sorted(results_dir.glob("*/markets.csv"))
    if not paths:
        sys.exit(f"no */markets.csv under {results_dir}")
    horizons, terciles, tables, tracking = [], [], [], []
    for path in paths:
        df = load_markets(path)
        horizons.append(horizon_fits(df))
        terciles.append(tercile_fits(df))
        tables.append(reliability(df))
        tracking.append(price_tracking(df))
        print(f"fitted {df['config'].iloc[0]}")
    h, t = pd.concat(horizons, ignore_index=True), pd.concat(terciles, ignore_index=True)
    h.to_csv(results_dir / "slopes_by_horizon.csv", index=False, float_format="%.5f")
    t.to_csv(results_dir / "slopes_by_volume_tercile.csv", index=False, float_format="%.5f")
    pd.concat(tables, ignore_index=True).to_csv(
        results_dir / "reliability.csv", index=False, float_format="%.5f"
    )
    pd.concat(tracking, ignore_index=True).to_csv(
        results_dir / "price_tracking.csv", index=False, float_format="%.5f"
    )
    differences_from_baseline(h).to_csv(
        results_dir / "slope_changes_from_baseline.csv", index=False, float_format="%.5f"
    )
    real = json.loads((HERE / "real_kalshi.json").read_text())
    (results_dir / "slopes.md").write_text(report(h, t, real))
    print(f"wrote slopes to {results_dir}")


if __name__ == "__main__":
    main(Path(sys.argv[1] if len(sys.argv) > 1 else "../results"))
