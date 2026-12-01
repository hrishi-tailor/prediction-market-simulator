"""Analysis sanity check: perfectly informed traders and no frictions give a slope close to 1.

Runs the simulator on experiments/sanity.json (or reads SANITY_CSV if set), then fits the
calibration regression at every horizon. The pass condition |b - 1| < 0.1 was fixed in the
project plan before the check was first run.
"""

import os
import subprocess
from pathlib import Path

import pytest

import analyze

REPO = Path(__file__).resolve().parents[2]
TOLERANCE = 0.1


@pytest.fixture(scope="module")
def sanity_markets(tmp_path_factory):
    if csv := os.environ.get("SANITY_CSV"):
        return analyze.load_markets(Path(csv))
    out = tmp_path_factory.mktemp("sanity")
    subprocess.run(
        [
            "dotnet",
            "run",
            "-c",
            "Release",
            "--project",
            str(REPO / "src/Simulation"),
            "--",
            "run",
            str(REPO / "experiments/sanity.json"),
            "--out",
            str(out),
        ],
        check=True,
    )
    return analyze.load_markets(out / "markets.csv")


@pytest.mark.parametrize("horizon", analyze.HORIZONS)
def test_frictionless_slope_is_close_to_one(sanity_markets, horizon):
    fits = analyze.horizon_fits(sanity_markets).set_index("horizon")
    b = fits.loc[horizon, "b"]
    assert abs(b - 1) < TOLERANCE, f"{horizon}: b = {b:.3f}"
