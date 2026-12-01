"""Writes experiments/*.json: the baseline and one-factor-at-a-time variations.

Every parameter is chosen here, before any experiment has run, and the generated files are
committed. Each variation changes exactly one thing from the baseline. See
experiments/PARAMETERS.md for why each value was chosen.

Run from the repo root:  uv run --no-project --python 3.12 python scripts/make_experiments.py
"""

import copy
import json
from pathlib import Path

OUT = Path("experiments")

# The study's horizons (30d, 7d, 1d, 1h) as steps before close, in a nominal 60-day market
# of 14,400 six-minute steps.
STEPS = 14_400
HORIZONS = {"30d": 7_200, "7d": 1_680, "1d": 240, "1h": 10}

BASELINE = {
    "name": "baseline",
    "description": "Kalshi-like baseline: 3 market makers, 1c tick, fees on, no longshot-preferring noise traders.",
    "seed": 1000,
    "markets": 5_000,
    "steps": STEPS,
    "horizons": HORIZONS,
    "trueProbability": {"min": 0.01, "max": 0.99},
    "exchange": {"tickSizeCents": 1, "feesEnabled": True},
    "informed": {
        "count": 10,
        "signalNoise": 0.5,
        "thresholdCents": 3,
        "size": 10,
        "maxPosition": 1_000,
        "activity": 0.2,
        "cashCents": 100_000,
    },
    "noise": {
        "count": 50,
        "minSize": 1,
        "maxSize": 5,
        "activity": 0.1,
        "longshotShare": 0.0,
        "longshotLean": 0.75,
        "cashCents": 100_000,
    },
    "makers": {
        "count": 3,
        "halfSpreadCents": 2,
        "size": 10,
        "skewCentsPerContract": 0.1,
        "widenCentsPerContract": 0.05,
        "inventoryLimit": 100,
        "referenceWeight": 0.2,
        "activity": 0.5,
        "cashCents": 100_000,
    },
}


def variant(name: str, seed: int, description: str, path: tuple[str, str], value: object) -> dict:
    config = copy.deepcopy(BASELINE)
    config["name"] = name
    config["seed"] = seed
    config["description"] = description
    section, key = path
    config[section][key] = value
    return config


def main() -> None:
    configs = [BASELINE]

    # Experiment 1: liquidity (number of market makers). Baseline has 3.
    for seed, count in zip((1101, 1102, 1105, 1110), (1, 2, 5, 10), strict=True):
        configs.append(variant(f"makers_{count}", seed, f"Baseline with {count} market maker(s).", ("makers", "count"), count))

    # Experiment 2: tick size. Baseline is 1c.
    configs.append(variant("tick_0.1", 1201, "Baseline with a 0.1c tick.", ("exchange", "tickSizeCents"), 0.1))

    # Experiment 3: fees. Baseline has fees on.
    configs.append(variant("fees_off", 1301, "Baseline with no taker fees.", ("exchange", "feesEnabled"), False))

    # Experiment 4: share of longshot-preferring noise traders. Baseline is 0.
    for seed, share in zip((1410, 1425, 1450), (0.10, 0.25, 0.50), strict=True):
        pct = round(share * 100)
        configs.append(
            variant(f"longshot_{pct}", seed, f"Baseline with {pct}% of noise traders preferring longshots.", ("noise", "longshotShare"), share)
        )

    # Machinery check, not an experiment: perfectly informed traders and no frictions.
    sanity = copy.deepcopy(BASELINE)
    sanity.update(
        name="sanity",
        seed=42,
        markets=2_000,
        description="Machinery check: perfectly informed traders (no signal noise, 0.5c threshold), no fees, 0.1c tick.",
    )
    sanity["exchange"] = {"tickSizeCents": 0.1, "feesEnabled": False}
    sanity["informed"]["signalNoise"] = 0.0
    sanity["informed"]["thresholdCents"] = 0.5
    configs.append(sanity)

    for config in configs:
        (OUT / f"{config['name']}.json").write_text(json.dumps(config, indent=2) + "\n")
        print(f"wrote {config['name']}")


if __name__ == "__main__":
    main()
