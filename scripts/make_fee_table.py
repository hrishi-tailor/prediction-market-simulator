"""Writes the Kalshi taker fee for every valid price, computed by the calibration study's code.

The C# fee (src/Exchange/KalshiFee.cs) is a port of pmcal.models.kalshi_taker_fee. The test
KalshiFeeTests compares it with this table, so the two can never drift apart.

Run from the repo root:
    uv run --no-project --with "pmcal @ git+https://github.com/hrishi-tailor/prediction-market-calibration@v1.2.0" \
        python scripts/make_fee_table.py
"""

from pathlib import Path

import numpy as np
from pmcal.models import kalshi_taker_fee

OUT = Path("tests/Tests/Data/kalshi_fee_table.csv")

# Prices in tenths of a cent, 1¢ to 99¢, as the simulator stores them.
tenths = np.arange(10, 991)
fees = kalshi_taker_fee(tenths / 1000)  # pmcal takes dollars and returns dollars

with OUT.open("w") as f:
    f.write("price_tenths_of_cent,fee_dollars\n")
    for t, fee in zip(tenths, fees, strict=True):
        f.write(f"{t},{fee:.12f}\n")
print(f"wrote {len(tenths)} rows to {OUT}")
