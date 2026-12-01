"""Unit tests of the analysis on synthetic data with a known answer."""

import numpy as np
import pandas as pd
import pytest

import analyze


def synthetic(b_true: float, n: int = 20_000, seed: int = 0) -> pd.DataFrame:
    """Markets whose outcomes follow P(Yes) = sigmoid(b_true * logit(price)) exactly."""
    rng = np.random.default_rng(seed)
    price = rng.uniform(0.03, 0.97, n)
    p_yes = 1 / (1 + np.exp(-b_true * np.log(price / (1 - price))))
    return pd.DataFrame(
        {
            "config": "synthetic",
            "market_id": np.arange(n),
            "event_id": np.arange(n),
            "platform": "synthetic",
            "horizon": "1d",
            "price": price,
            "spread": 0.02,
            "outcome": (rng.uniform(size=n) < p_yes).astype(int),
            "volume": rng.integers(1, 1000, n),
        }
    )


@pytest.mark.parametrize("b_true", [0.8, 1.0, 1.3])
def test_recovers_a_known_slope(b_true):
    result = analyze.fit(synthetic(b_true))
    assert result["b_low"] < b_true < result["b_high"]


def test_drops_wide_spreads_and_missing_quotes():
    df = synthetic(1.0, n=10)
    df.loc[0, "spread"] = 0.11
    df.loc[1, "price"] = np.nan
    df.loc[2, "spread"] = 0.10  # exactly the study's limit is kept
    kept = analyze.usable(df)
    assert set(kept.index) == set(range(2, 10))


def test_terciles_split_markets_into_thirds():
    df = synthetic(1.0, n=3_000)
    out = analyze.tercile_fits(df)
    assert list(out["volume_tercile"].astype(str)) == ["Low", "Mid", "High"]
    assert out["n"].sum() == 3_000
