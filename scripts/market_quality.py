"""Market-quality check for a mechanics run: does the simulated market function at all?

This deliberately does NOT compute a calibration slope. It is used only to check, before any
experiment runs, that the baseline produces a working market. The criteria were written down
before they were first evaluated (see experiments/PARAMETERS.md):
  1. at least 90% of 1-day observations have a two-sided quote with spread <= 10c;
  2. the median |midpoint - true probability| at 1 day is at most 5c.

Usage: uv run --no-project --python 3.12 --with pandas python scripts/market_quality.py <markets.csv>
"""

import sys

import pandas as pd

df = pd.read_csv(sys.argv[1])
for horizon, g in df.groupby("horizon", sort=False):
    usable = g["price"].notna() & (g["spread"] <= 0.10)
    err = (g.loc[usable, "price"] - g.loc[usable, "true_p"]).abs()
    print(
        f"{horizon:>4}: usable quote {usable.mean():6.1%}   median |mid - p| {err.median() * 100:5.2f}c   "
        f"median spread {g['spread'].median() * 100:5.2f}c"
    )
