# Prediction Market Exchange Simulator

An agent-based simulator of a binary prediction-market exchange, written in C# (.NET 8). It
asks **which market mechanisms produce the favourite–longshot bias** measured in my study
[Are Prediction Markets Calibrated?](https://github.com/hrishi-tailor/prediction-market-calibration).
It answers by simulating thousands of markets under controlled changes and fitting the
*same* calibration regression to simulated and real prices.

## The question

The study found that on Kalshi, cheap contracts are overpriced and expensive ones
underpriced, and that this grows toward close. The calibration slope b, from
P(Yes) = sigmoid(a + b·logit(price)), is 1.02 thirty days out and 1.22 one hour out (b = 1 is
calibrated; b > 1 means longshots are overpriced). It is strongest in thinly traded markets,
and partly mimicked by whole-cent ticks. The study measured the bias but couldn't say what
causes it. This project tests four candidate mechanisms one at a time: **liquidity, tick
size, fees, and noise traders who prefer longshots**.

## Short answer

**None of the four, as modelled, reproduces Kalshi's pattern.** Tick size and fees have no
detectable effect. Thinner liquidity pushes the slope *down*, not up. A preference for
longshots among 10% of noise traders produces a slope of 1.26 thirty days out, but instead
of growing toward close, it overwhelms the capacity-limited informed traders, and prices
stop tracking information. Full write-up: [results/RESULTS.md](results/RESULTS.md).

![Simulated vs real slopes](results/figures/slopes_by_experiment.png)

## Results

5,000 simulated markets per configuration; 95% CIs. Real Kalshi numbers are from the study's
published results (tag `v1.2.0`).

| Calibration slope b | 30d | 7d | 1d | 1h |
|---|---|---|---|---|
| **Real Kalshi** | 1.02 (0.96–1.09) | 1.09 (1.05–1.14) | 1.11 (1.07–1.15) | 1.22 (1.17–1.27) |
| Simulated baseline | 0.94 (0.88–1.00) | 0.89 (0.83–0.95) | 0.90 (0.84–0.96) | 0.94 (0.88–1.00) |
| 1 market maker (thin) | 0.76 (0.68–0.85) | 0.71 (0.63–0.79) | 0.72 (0.64–0.80) | 0.75 (0.67–0.83) |
| 10 market makers (thick) | 0.91 (0.85–0.97) | 0.89 (0.83–0.94) | 0.90 (0.84–0.96) | 0.88 (0.82–0.94) |
| 0.1¢ tick | 0.87 (0.81–0.93) | 0.87 (0.82–0.93) | 0.88 (0.82–0.94) | 0.90 (0.84–0.96) |
| No fees | 0.89 (0.83–0.95) | 0.86 (0.81–0.92) | 0.87 (0.81–0.93) | 0.86 (0.80–0.92) |
| 10% longshot-preferring noise traders | **1.26 (1.17–1.35)** | 0.71 (0.61–0.81) | 0.18 (0.12–0.24) | 0.10 (0.04–0.15) |
| Sanity check: perfect information, no frictions | 0.95 (0.85–1.04) | 0.99 (0.89–1.09) | 0.97 (0.87–1.07) | 0.94 (0.85–1.04) |

More configurations (2 and 5 makers; 25% and 50% longshot shares), changes from the baseline
with CIs, volume terciles and reliability tables: [results/slopes.md](results/slopes.md) and
[results/RESULTS.md](results/RESULTS.md).

**Why the baseline slope sits below 1:** prices are right on average but noisy, because
informed traders see the true probability only through noisy signals. Noise in the price
attenuates a regression slope toward zero. With perfectly informed traders (the sanity check)
the slope is 0.94–0.99 and every CI contains 1.

## Design

```
Simulation (console app) ──> Agents ──> Exchange (engine; no dependencies)
        │
        └── markets.csv ──> analysis/ (Python; imports the study's own code)
Tests ──> all three          Benchmarks ──> Exchange
```

- **Exchange** (`src/Exchange`): one limit order book per market with price-time priority.
  - Prices are integers in tenths of a cent (1¢–99¢), with a 1¢ or 0.1¢ tick. Cash is
    `decimal`, so conservation is checked exactly.
  - Each side of the book is an array indexed by price, holding a FIFO `LinkedList` per
    level, plus a dictionary from order id to node for O(1) cancels.
  - Limit and market orders, cancels, partial fills and self-trade prevention.
  - A risk check keeps every balance non-negative.
  - Kalshi's taker fee, 0.07·P·(1−P) per contract, ported from the study and checked
    against it at all 981 prices.
  - Every accept, reject, fill, cancel and settlement is logged as an immutable record.
- **Agents** (`src/Agents`):
  - *Informed traders* get one noisy signal of the true probability and trade when the
    edge after fees beats a threshold, up to a position limit.
  - *Noise traders* send random market orders. A configurable share buy the side priced
    under 50¢ 75% of the time.
  - *Market makers* quote around a moving average of trade prices, skewing and widening
    with inventory.
- **Simulation** (`src/Simulation`):
  - Each market draws its true probability, resolves Yes/No from it at close, and runs
    14,400 steps (a nominal 60 days).
  - Prices are recorded at the study's horizons (30d, 7d, 1d, 1h) as fractions of the
    market's life.
  - Every market has its own seed derived from the config seed, so runs are reproducible and
    independent of thread count.
- **Analysis** (`analysis/`):
  - Imports `pmcal` from the study at `v1.2.0` and fits its `calibration_fit` with the
    study's filters (midpoint price, spread ≤ 10¢). Nothing is reimplemented.
- **Parameters** were fixed and committed before any results
  ([experiments/PARAMETERS.md](experiments/PARAMETERS.md)). Its log covers the one round of
  pre-experiment market-quality checks, which used no calibration slopes.

[LEARNING.md](LEARNING.md) explains every component and the C# features used.

## Performance

Matching-engine throughput, measured with BenchmarkDotNet on an Apple M4 Pro (.NET 8.0.34,
one thread). The stream mixes market orders, crossing and passive limit orders, and cancels,
and holds the book at the stated depth
([details](results/benchmarks/matching-engine.md)):

| Resting orders per side | Time per operation | Throughput |
|---|---|---|
| 10 | 102.8 ns | ≈ 9.7 million operations/s |
| 100 | 104.4 ns | ≈ 9.6 million operations/s |
| 1,000 | 112.3 ns | ≈ 8.9 million operations/s |

A full 5,000-market experiment, 0.6–1.2 billion contracts traded, took between 66 and 298
seconds on the same machine using all cores (each `run.json` records its time; timings varied
with other load on the machine).

## Tests

- **53 C# tests** (xUnit):
  - matching: price-time priority, partial fills, cancels, market orders sweeping levels,
    self-trade prevention, tick and risk checks;
  - fees and settlement;
  - property tests: 4 × 20,000 random orders, checking after every one that the book isn't
    crossed, cash is exactly conserved and positions net to zero;
  - determinism: the same seed gives an identical event log, and output is identical on 1 or
    8 threads;
  - agent behaviour.
- **9 Python tests**:
  - the regression recovers known slopes from synthetic data;
  - the frictionless sanity check, which needs |b − 1| < 0.1 at every horizon.
- CI runs both on every push.

## Limitations

- **The true probability is fixed for the life of a market, and no news arrives.** So any
  trend toward close can only come from the opening price converging. The baseline shows
  no trend.
- **Small, stylised agents.** There are ten informed traders with one fixed signal each,
  market makers who learn only from trades, and a simple "cheap side" longshot rule. Other
  reasonable designs could behave differently. These results say what *this* model does,
  not what Kalshi's traders do.
- **Agent strength was set by market-quality checks.** The informed traders' activity, size
  and position limit were raised until the baseline market functioned (usable quotes, prices
  tracking information); this used no slopes. The longshot results depend on that position
  limit.
- **No stable bias.** The longshot result shows the mechanism can push the slope above 1, but
  in this model it doesn't settle into a stable bias.
- **One market, one asset.** There are no cross-market arbitrage, interest-rate or
  carry effects.

## How to run

Requires the .NET 8 SDK and [uv](https://docs.astral.sh/uv/).

```bash
dotnet build && dotnet test
```

```bash
dotnet run -c Release --project src/Simulation -- run experiments/baseline.json --out results/baseline
```

```bash
scripts/run_experiments.sh
```

```bash
cd analysis && uv run python analyze.py ../results && uv run python figures.py ../results
```

```bash
dotnet run -c Release --project benchmarks/Benchmarks
```

Options for `run`: `--markets N` for a quick smaller run, `--threads N`, and `--events N` to
write the full event log of the first N markets to `events.csv`.

## Layout

```
src/Exchange      order book, matching engine, fees, events
src/Agents        informed traders, noise traders, market makers
src/Simulation    runner and CLI
tests/Tests       xUnit tests
benchmarks/       BenchmarkDotNet
experiments/      the configurations (JSON) and PARAMETERS.md
analysis/         Python analysis using the study's pmcal package
results/          slopes, reliability tables, figures, benchmark report, RESULTS.md
scripts/          experiment generator, runner, fee table, market-quality check
```

MIT licence.
