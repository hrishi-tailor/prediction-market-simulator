# Results

All numbers come from the files in this folder: `slopes.md`, `slopes_by_horizon.csv`,
`slopes_by_volume_tercile.csv`, `slope_changes_from_baseline.csv`, `reliability.csv` and
`price_tracking.csv` (written by `analysis/analyze.py`), and each configuration's `run.json`. Each configuration
simulated 5,000 markets of 14,400 steps with parameters fixed before any results
(`experiments/PARAMETERS.md`). The raw `markets.csv` files are not committed; rerunning
`scripts/run_experiments.sh` reproduces them byte for byte (each `run.json` records the
event-log hash).

![Slopes by experiment](figures/slopes_by_experiment.png)

## Headline

**None of the four mechanisms, as modelled here, reproduces the Kalshi pattern.** Real Kalshi
has slopes above 1 that grow toward close (1.02 → 1.09 → 1.11 → 1.22). The simulated
frictionless-information baseline has slopes *below* 1 at every horizon (0.89–0.94), with no
trend toward close.

| Horizon | Real Kalshi | Simulated baseline |
|---|---|---|
| 30d | 1.02 (0.96–1.09) | 0.94 (0.88–1.00) |
| 7d | 1.09 (1.05–1.14) | 0.89 (0.83–0.95) |
| 1d | 1.11 (1.07–1.15) | 0.90 (0.84–0.96) |
| 1h | 1.22 (1.17–1.27) | 0.94 (0.88–1.00) |

## Experiment by experiment

Changes are config minus baseline, with 95% CIs (configs use independent seeds).

### 1. Liquidity (number of market makers)

| Makers | b at 1 day | Change vs baseline | Usable quotes at 1 day |
|---|---|---|---|
| 1 | 0.72 (0.64–0.80) | −0.18 (−0.28 to −0.08) | 35.7% |
| 2 | 0.83 (0.76–0.89) | −0.07 (−0.16 to +0.01) | 74.2% |
| 3 (baseline) | 0.90 (0.84–0.96) | – | 93.3% |
| 5 | 0.92 (0.86–0.98) | +0.02 (−0.06 to +0.11) | 99.9% |
| 10 | 0.90 (0.84–0.96) | +0.00 (−0.08 to +0.09) | 100.0% |

Thinner books make the slope go **down**, the opposite of Kalshi, where the least-traded
third has the highest slope (1.18 vs 1.02). With one maker, prices are noisier and most
observations fail the 10¢ spread filter. Within the baseline, slopes by lifetime-volume
tercile show no gradient either: 0.93 (0.84–1.02), 0.88 (0.77–0.99) and 0.85 (0.72–0.98),
from least to most traded. Above three makers, adding more changes nothing detectable.

### 2. Tick size

1¢ (baseline) 0.90 (0.84–0.96) vs 0.1¢ 0.88 (0.82–0.94) at 1 day; change −0.02 (−0.10 to
+0.07). No detectable effect at any horizon. Refitting on 5–95¢ prices also changes
little (baseline 0.93, 0.1¢ tick 0.87). In this model the whole-cent tick doesn't distort
the slope. The study found the tick mattered at the extremes, so this is another mismatch.

### 3. Fees

On (baseline) 0.90 (0.84–0.96) vs off 0.87 (0.81–0.93) at 1 day; change −0.03 (−0.11 to
+0.06). No detectable effect at any horizon. Kalshi's fee is largest at 50¢ and only
1.75¢ even there, small next to the 3¢ edge informed traders require and the makers' 2¢
half-spread.

### 4. Longshot-preferring noise traders

| Share | 30d | 7d | 1d | 1h |
|---|---|---|---|---|
| 0% (baseline) | 0.94 (0.88–1.00) | 0.89 (0.83–0.95) | 0.90 (0.84–0.96) | 0.94 (0.88–1.00) |
| 10% | **1.26 (1.17–1.35)** | 0.71 (0.61–0.81) | 0.18 (0.12–0.24) | 0.10 (0.04–0.15) |
| 25% | 0.15 (−0.03–0.34) | 0.07 (−0.12–0.27) | −0.19 (−0.38–0.00) | 0.19 (−0.01–0.38) |
| 50% | −0.50 (−1.47–0.48) | 0.17 (−0.85–1.18) | 0.83 (−0.17–1.84) | −0.07 (−1.07–0.93) |

This is the only mechanism that pushes the slope above 1, and only briefly. With 10% of
noise traders preferring longshots, the 30-day slope is 1.26, a favourite–longshot bias
comparable in size to Kalshi's 1-hour slope. At 30 days, contracts priced 20–30¢ resolved
Yes only 16.6% of the time (`reliability.csv`).

But the effect doesn't build toward close as it does on Kalshi. It **breaks the market**:

- The rule "buy the side priced under 50¢" pushes every price toward 50¢. That demand
  never stops, and informed traders can only absorb it up to their position limits. Once
  they are full, nothing anchors the price.
- After that, prices are set by uninformed flow and inventory-constrained market makers. The
  book can empty on one side and crash to 1¢, then rebound. Market 212 in
  `longshot_10/markets.csv` (p = 0.92) went 86¢ → 1.5¢ → 63¢ across the 7d, 1d and 1h horizons. At 1 day, contracts priced under 2¢
  resolved Yes 73.5% of the time.
- With a 25% or 50% share, the price is pinned near 50¢: at 1 day the mean price is
  49–51¢ in every true-probability bucket, from p ≤ 0.1 to p > 0.9, and its correlation
  with the true probability is about zero (−0.04 and 0.02; `price_tracking.csv`). The slope is then uninformative,
  which is why its CI is so wide.

So the slope falls toward close, the opposite of Kalshi's rising slope. A share of 0.75 for
the lean and 10–50% for the share were chosen up front; they weren't tuned to make the
first horizon match.

## Why the baseline slope is below 1

Prices in the baseline are right on average: at 1 day the mean price is within 3¢ of the
realised Yes rate in every true-probability bucket (`price_tracking.csv`). But each one carries noise
(standard deviation about 4–10¢): informed traders see p only through a noisy
signal, and only ten of them trade. Regressing outcomes on a noisy predictor flattens the
fitted relationship, so the slope comes out below 1. This is the same *attenuation* that
any regression with measurement error in x shows. The sanity check, with perfectly informed
traders, gives 0.94–0.99 (all CIs include 1), consistent with that explanation.

One implication for the real data, offered as a consideration rather than a result: real
prices are noisy too, so this kind of attenuation would push measured Kalshi slopes *down*.
The bias the study measured would have to overcome it.

## What this does and doesn't show

- It shows that in this model, frictions (tick size, fees) and thin liquidity on their own
  don't produce a slope above 1, and thin liquidity pushes it the other way.
- It shows that a behavioural preference for longshots can produce a slope above 1 (1.26 at
  30 days with a 10% share). But with capacity-limited informed traders, persistent demand
  of this kind eventually overwhelms prices instead of producing a stable bias that grows
  toward close.
- It doesn't show that these mechanisms are absent from Kalshi. The model is small and
  stylised:
  - p is fixed for the whole market, with no news arriving;
  - there are ten informed traders and one fixed signal each;
  - the longshot rule is a simple threshold at 50¢;
  - the market makers learn only from trades.
  Any of these could matter. In particular, the plan noted that with p fixed, the horizon
  trend can only come from the opening price converging, and the baseline indeed shows no
  trend.
- The baseline's agent strengths were set by pre-experiment market-quality checks (logged
  in `experiments/PARAMETERS.md`), never by looking at slopes.
