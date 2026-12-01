# Parameters

Every parameter is fixed in `scripts/make_experiments.py`, which writes the JSON files in
this folder. They were committed **before any calibration slope was computed** on simulated
data. Each experiment changes exactly one thing from the baseline.

## Market and timing

| Parameter | Value | Why |
|---|---|---|
| Markets per configuration | 5,000 | Gives a slope CI roughly as tight as the study's at 1 day |
| Steps per market | 14,400 | A nominal 60-day market in 6-minute steps |
| Horizons (steps before close) | 30d = 7,200; 7d = 1,680; 1d = 240; 1h = 10 | The study's horizons as fractions of a 60-day life |
| True probability | Uniform(0.01, 0.99) | Simple, neutral, with enough markets near the extremes |
| Tick | 1¢ | Kalshi's standard tick |
| Fees | on, 0.07·P·(1−P) per contract, taker only | Kalshi's fee, from the study's code |

## Agents (baseline)

| Agent | Count | Settings | Why |
|---|---|---|---|
| Informed | 10 | signal noise σ = 0.5 in log-odds; acts when edge after fees ≥ 3¢; 10 contracts per order; position limit 1,000; acts with probability 0.2 per step; 100,000¢ cash | Imperfect, finite information: one trader's signal is off by about ±12¢ at 50¢, and the ten together are much closer |
| Noise | 50 | market orders of 1–5 contracts, buy/sell 50/50; acts with probability 0.1 per step; 100,000¢ cash | Uninformed flow |
| Longshot-preferring noise | 0% of noise traders at baseline | buys the side priced under 50¢ with probability 0.75 | Baseline zero, so experiments 1–3 isolate mechanical effects. 0.75 is a round number, not fitted to any data |
| Market makers | 3 | half-spread 2¢; 10 contracts per side; skew 0.1¢ and widen 0.05¢ per contract of inventory; inventory limit 100; reference moves 20% of the way to the last trade each turn, starting at 50¢; acts with probability 0.5 per step; 100,000¢ cash | A modest book, with makers who learn only from trades |

Cash is large enough that the risk check almost never binds (rejections are reported in each
run's `run.json`).

## Experiments

1. **Liquidity:** 1, 2, 3 (baseline), 5, 10 market makers; also slopes by volume tercile within the baseline.
2. **Tick size:** 1¢ (baseline) vs 0.1¢; fitted on all prices and on 5–95¢.
3. **Fees:** on (baseline) vs off.
4. **Longshot preference:** 0% (baseline), 10%, 25%, 50% of noise traders.

`sanity.json` is not an experiment: it checks the machinery with perfectly informed traders
(σ = 0, 0.5¢ threshold), no fees and a 0.1¢ tick. The pass condition, |b − 1| < 0.1 at
every horizon, was fixed before it was first run.

## How the baseline was settled (mechanics checks before any slopes)

The plan proposed informed traders acting with probability 0.05, 5 contracts per order, no
position limit, and smaller cash balances (informed 10,000¢, noise 2,000¢). Before running
any experiment, the baseline was checked to make sure it produced a working market at all.
These checks used a separate seed (999), 200 markets, and **only these two criteria, written
down before they were first evaluated**. No calibration slope was computed.

1. At least 90% of 1-day observations have a two-sided quote with spread ≤ 10¢ (the study's filter).
2. Median |midpoint − true probability| at 1 day ≤ 5¢: prices respond to information.

`scripts/market_quality.py` computes them. (Before these, a 56-market smoke run on the real
baseline seed, 1000, checked that the runner worked. It showed one market's price wandering
from 12¢ to 96¢ with p = 0.37, and v0's quality numbers; no slope was computed.) Every attempt:

| Version | Change | Usable quotes at 1d | Median \|mid − p\| at 1d | Rejected orders | Result |
|---|---|---|---|---|---|
| v0 | Plan values, with cash raised to 100,000¢ for everyone so the risk check rarely binds | 90.5% | 7.47¢ | 18,073 | Fails 2 |
| v1 | Informed act with prob 0.2, 10 contracts | 91.0% | 5.52¢ | 1,907,754 | Fails 2; informed traders with different signals trade with each other until they run out of cash |
| v2 | v0 plus an informed position limit of 200 (a design fix for the problem in v1) | 93.0% | 8.69¢ | 0 | Fails 2 |
| v3 | v2 with informed prob 0.2, 10 contracts | 92.0% | 5.09¢ | 0 | Fails 2 |
| v4 | v3 with position limit 1,000 | 92.0% | 4.76¢ | 0 | **Passes; adopted** |

Why v0–v3 fail: noise traders' net buying builds up over the market (roughly ±900 contracts
over 14,400 steps), and with small informed position limits there is nobody to absorb it, so
the price drifts away from what the informed traders believe. A median error of about 4–5¢
is close to the floor this information structure allows: ten signals with σ = 0.5 average
out to about ±4¢ at 50¢.

The parameters changed were the informed traders' activity, order size and position limit.
Those set how strongly information reaches prices. Nothing was chosen by looking at
calibration slopes.
