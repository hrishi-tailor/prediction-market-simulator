# Learning notes

This file explains each major component, the C# features it uses, and why. It grows with
each milestone.

## The solution and its projects

A .NET **solution** (`PredictionMarketSimulator.sln`) groups several **projects**. Each project
(`.csproj`) compiles to one assembly: a `.dll` library or an executable.

| Project | Kind | Depends on | Role |
|---|---|---|---|
| `src/Exchange` | library | nothing | Order book, matching, fees, event log |
| `src/Agents` | library | Exchange | Trading strategies |
| `src/Simulation` | console app | Agents, Exchange | Runs experiments and writes CSV |
| `tests/Tests` | xUnit tests | all three | Correctness checks run in CI |
| `benchmarks/Benchmarks` | console app | Exchange | BenchmarkDotNet throughput |

Why separate projects: the compiler enforces the dependency direction. The engine cannot
accidentally depend on agent code, because `Exchange.csproj` has no reference to `Agents`.
That keeps the engine testable and benchmarkable on its own.

## Shared build settings

`Directory.Build.props` sits at the repo root, and MSBuild applies it to every project
underneath, so settings live in one place:

- `Nullable` = `enable`: **nullable reference types**. A `string` can never be null, while a
  `string?` might be, and the compiler warns when you use a possibly-null value without
  checking it. Many classic bugs become compile-time warnings.
- `TreatWarningsAsErrors`: those warnings fail the build, so they can't pile up.
- `ImplicitUsings`: common namespaces (`System`, `System.Collections.Generic`, `System.Linq`,
  …) are imported automatically.
- `LangVersion` = 12: C# 12, the version that ships with .NET 8.
- `InvariantGlobalization`: number formatting never depends on the machine's locale, so
  CSV output is identical everywhere (a decimal point is always `.`).

`global.json` pins the .NET SDK to 8.0.x. That matters for reproducibility: a seeded
`System.Random` is only guaranteed to give the same sequence within a runtime version.

## Exchange: the matching engine (`src/Exchange`)

### Units: integer prices, `decimal` cash

- **Prices are `int`s counting tenths of a cent** (`Prices.cs`). 1¢ is 10, the 100¢ payout is
  1000, and valid prices run 10–990. With the default 1¢ tick a price must be a multiple of
  10; the finer 0.1¢ tick allows any whole number. Integers compare exactly (no
  `0.1 + 0.2 != 0.3` surprises), and they can index an array, which the order book uses.
- **Cash is `decimal`, in cents** (`Account.cs`). `double` is binary floating point and can't
  represent 0.1 exactly; `decimal` is base 10, so a fee of 1.12¢ really is 1.12. That lets the
  conservation tests demand *exact* equality of total cash before and after, so even a
  one-ten-thousandth-of-a-cent leak would fail a test. `decimal` is slower than `double`, but
  the engine still handles about 9 million operations a second (see Benchmarks below).
- `const` (`Prices.Payout`, `KalshiFee.Rate`) is a compile-time constant; the `m` suffix
  (`0.07m`) makes a literal a `decimal` rather than a `double`.

### One book, signed positions

A binary market has Yes and No contracts, but buying No at 30¢ is economically the same as
selling Yes at 70¢. So there is one Yes book, and a position is a signed number of Yes
contracts. A negative position is short Yes (= long No). At settlement every Yes contract
pays 100¢ if Yes, so the total payout is 100¢ × (sum of positions) = 0: settlement only moves
cash between traders, and total cash is conserved.

### The order book (`OrderBook.cs`)

Price-time priority means: best price first; at the same price, earliest order first.

- Each side is an **array indexed by price** (`LinkedList<Order>?[]`, length 991). Because
  prices are bounded small integers, "the queue at 42¢" is just `_asks[420]`. A sorted tree
  (`SortedDictionary`) would also work, but it does extra work to stay sorted that the array
  gets for free.
- Each slot is a **`LinkedList<Order>`**, the FIFO queue. New orders go to the back
  (`AddLast`), and fills take from the front (`First`). A linked list rather than `Queue<T>`
  because a cancel removes an order from the *middle*, which `Queue<T>` can't do.
- A **`Dictionary<long, LinkedListNode<Order>>`** maps an order id to its node, so a cancel
  finds the order and unlinks it in O(1), with no scanning.
- `BestBid`/`BestAsk` are **cached** as `int?`. The `?` makes the type *nullable*: `null`
  means that side is empty. They only change when an order arrives at a better price, or the
  best level empties, and then the code walks outward to the next occupied price (at most a
  few hundred array reads).
- `int[]` arrays of total quantity per level make `QuantityAt` and `Depth` cheap.
- `??=` in `levels[order.Price] ??= new LinkedList<Order>()` means "create the list if that
  slot is still null". `is { Count: > 0 }` is a *property pattern*: "not null, and its Count is
  above zero".
- `Depth` uses `yield return`, making it an *iterator*: it produces levels one at a time as the
  caller loops, without building a list.

### Matching (`MatchingEngine.cs`)

`Submit` does four things in order:

1. **Validate**: a known agent, positive quantity, price within 1–99¢, on the tick, and the
   **risk check** (below). A failure is logged as `OrderRejected`.
2. **Match**: while the order has quantity left and the best opposite price crosses it,
   trade with the oldest order at that price. The trade happens at the *resting* order's
   price (the maker set it; the taker accepted it). If the resting order belongs to the same
   trader, it is cancelled instead (**self-trade prevention**): trading with yourself would
   only pay a fee for nothing.
3. **Rest or cancel the remainder**: a limit order's leftover rests on the book; a market
   order's leftover is cancelled, so a market order never rests.
4. **Log** every step as an event.

**The risk check** imagines the worst case for each outcome, with every open order filled:
if Yes, all the trader's sells fill and each loses (100¢ − price); if No, all the buys fill
and each loses its price. Cash must stay non-negative in both cases, after reserving the
largest possible fee (1.75¢, at 50¢) per contract. The engine keeps running totals of each
account's open buy and sell quantity and notional, so the check doesn't loop over orders.
Market orders are checked at the worst price (99¢ to buy, 1¢ to sell).

### Fees (`KalshiFee.cs`, `ExchangeRules.cs`)

`0.07 × P × (1 − P)` dollars per contract, ported from `pmcal.models.kalshi_taker_fee` in the
calibration study. Like the study, it's the large-order rate, ignoring Kalshi's round-up to
the next cent per order. Only the taker pays, the fee goes to `FeesCollected`, and
`ExchangeRules.FeesEnabled` switches it off. A test checks the C# fee against a table that
`scripts/make_fee_table.py` generated by calling the Python function itself.

`ExchangeRules` is a **positional record**: `record ExchangeRules(int TickSize = 10, bool
FeesEnabled = true)` makes the compiler write the constructor, read-only properties,
value-based `Equals`, and a readable `ToString`. Records suit small immutable settings.

### Events (`Events.cs`, `IEventSink.cs`)

Every accept, reject, fill, cancel and resolution becomes an immutable **record**
deriving from the **abstract record** `ExchangeEvent`. Each has a `Sequence` number and the
simulation `Step`. Each overrides `ToCsv()`, so every event can be written as one line.

The engine writes to an **interface**, `IEventSink`, so it doesn't care where events go:
`ListEventSink` keeps them (tests), `CsvEventSink` writes a file, `HashingEventSink` feeds each
line to SHA-256 so two runs can be compared by one hash, `NullEventSink` drops them
(benchmarks), and `FanOutEventSink` sends to several. Swapping behaviour by passing in a
different object that implements an interface is called *dependency injection*. Here it is
done by hand, through the constructor.

### Access modifiers

- `public`: anyone can use it.
- `internal`: only code in the same project (assembly). The book's `Add`, `Fill` and `Remove`
  are internal, so agents (in another project) can *read* the book but can only change it
  through the engine, which keeps accounts and the log in step.
- `private`: only the class itself. `{ get; internal set; }` means anyone can read a property
  but only the Exchange project can set it (`Order.Remaining`, `Account.Cash`).
- `sealed`: the class can't be subclassed. That's the default choice unless inheritance is
  intended.

## Tests (`tests/Tests`)

xUnit runs any method marked `[Fact]` (one case) or `[Theory]` with `[InlineData(...)]`
(the same test with several inputs). `Assert.Single` checks that a sequence has exactly one
item and returns it.

- `MatchingTests`: price priority, time priority, trades at the maker's price, partial fills,
  market orders sweeping levels, cancels (including from the middle of a queue and after a
  partial fill), self-trade prevention, tick and range validation, and the risk check.
- `FeeAndSettlementTests`: fee parity with the Python study at all 981 prices, maker/taker fee
  handling, the fee switch, settlement both ways with conservation.
- `RandomOrderFlowTests`: a *property test*. Four seeded runs of 20,000 random orders and
  cancels each. After *every* operation it checks that the book isn't crossed, that cash plus
  fees is exactly conserved, that positions sum to zero, that no balance is negative, and that
  the cached best prices and level totals match the orders actually resting. It also asserts
  that the random flow really produced fills, rejects and self-trades, so the test can't pass
  by accident.

## Agents (`src/Agents`)

### The base class and inheritance

`Agent` is an **abstract class**: it holds what every trader has (an id and an activity
probability) and declares `abstract void Act(...)` with no body. You can't create a plain
`Agent`; each concrete agent (`InformedTrader`, `NoiseTrader`, `MarketMaker`) inherits from it
with `: Agent` and must `override` `Act`. The simulation keeps a `List<Agent>` and calls
`agent.Act(...)` without caring which kind it is. That's *polymorphism*: the right `Act` runs
for each object.

A constructor like `public NoiseTrader(...) : base(id, activity)` passes the shared
arguments up to `Agent`'s constructor.

### What agents can touch: `MarketAccess`

Agents never receive the `MatchingEngine`. Each gets a `MarketAccess` bound to its own id,
which exposes best bid/ask, last trade, its own position, and methods to place or cancel
*its own* orders. It also rounds prices onto the tick grid (`FloorToTick`/`CeilingToTick`).
This is *encapsulation*: a strategy bug can't move someone else's cash or peek at the true
probability.

### The three strategies

- **InformedTrader**: at the start of a market it receives one private signal,
  `sigmoid(logit(p) + σ·Z)` with Z standard normal, so the error is symmetric in log-odds
  (the same scale the calibration regression uses). On a turn it cancels what it had
  resting, then finds the highest price where *value − price − fee ≥ threshold* and buys if
  the best ask is at or below it (or the mirror image for selling). A position limit caps
  its risk. Without one, traders with different signals trade with each other forever
  (see `experiments/PARAMETERS.md`).
- **NoiseTrader**: a market order of random size. Ordinary ones buy or sell 50/50.
  Longshot-preferring ones buy the cheap side (price under 50¢) with probability 0.75.
  Buying No is a *sell* on the Yes book.
- **MarketMaker**: keeps a reference price, an exponential moving average of the last trade
  price (`reference += weight × (last − reference)`) starting at 50¢. It quotes around
  `reference − skew × inventory`, with half-spread `base + widen × |inventory|`. When long it
  quotes lower (to sell), and when holding more risk it quotes wider. It stops quoting the
  side that would breach its inventory limit.

### C# features

- `Probability.StandardNormal` uses the **Box–Muller transform**, because `System.Random`
  only gives uniform numbers.
- `is int bid && ... is int ask` is a **type pattern** that tests a nullable `int?` for a value
  and unwraps it into a new variable in one step.
- `MarketMakerSettings` is a **positional record** used as a bundle of settings.
- **Pattern combinators**: `Noise.LongshotShare is < 0 or > 1` reads as it sounds.

## Simulation (`src/Simulation`)

### One market (`MarketRunner.cs`)

1. **Seed**: `SeedDerivation.ForMarket(configSeed, marketId)` mixes the two numbers with
   SplitMix64 into the seed for this market's own `System.Random`. Neighbouring markets get
   unrelated seeds, and any market can be rerun alone.
2. **Nature moves first**: p ~ Uniform(min, max), and the outcome is Yes with probability p.
   Both are drawn at the start, before any agent exists. Agents never see either; informed
   traders only see their noisy signal.
3. **Agents and accounts** are created.
4. **Steps**: each step, every agent gets a turn with its own probability (a coin flip with
   `rng.NextDouble() < activity`). The agents with turns are shuffled (`Random.Shuffle`, new
   in .NET 8), so no agent always goes first.
5. **Horizons**: at fixed numbers of steps before close, the best bid and ask are recorded.
6. **Close**: the runner checks that contracts net to zero, then resolves the market. It then
   checks that cash plus fees equals the starting total, *exactly*, and throws an exception
   otherwise. So every simulated market is also a conservation test.

### Many markets (`ExperimentRunner.cs`)

`Parallel.For` runs markets on all CPU cores. That's safe because markets share nothing.
Each market writes only to its own slot `results[marketId]`, and files are written
afterwards in market order, so the output is byte-for-byte identical whether one thread or
eight ran it (a test checks this). `run.json` records the config, git commit, .NET version,
runtime, rejected orders by reason, and one SHA-256 over all markets' event-log hashes.

### Configuration (`SimulationConfig.cs`)

Each experiment is a JSON file in `experiments/`, read with **System.Text.Json** into
records. `required` properties make a missing field an error, and
`UnmappedMemberHandling.Disallow` makes a misspelled field an error too, so a typo can't
silently fall back to a default. `config with { Markets = 50 }` is a **`with` expression**: a
copy of a record with one property changed (used by `--markets` for quick runs).

### Reproducibility

The same config file and seed always give the same `markets.csv` and the same event hash,
on any number of threads. One caveat: `System.Random(seed)` is guaranteed stable within a
.NET version, so `global.json` pins the SDK. A future .NET could in principle change the
sequence.

## Analysis (`analysis/`, Python)

The analysis is Python because the calibration study is Python, and the point is to fit
*exactly* the same regression to simulated and real markets.

- `pyproject.toml` installs the study's package, `pmcal`, straight from GitHub at tag
  `v1.2.0`. `analyze.py` imports `pmcal.models.calibration_fit` (the logistic regression with
  event-clustered standard errors), `models.volume_terciles`, `models.slopes_by` and
  `pmcal.dataset.MAX_SPREAD`. Nothing is copied, so a simulated slope and a real slope are
  computed by the same lines of code.
- **Same measurement as the study**: the price is the bid/ask midpoint; observations with a
  missing side or a spread over 10¢ are dropped; there's a 5–95¢ refit at each horizon; and
  terciles of lifetime volume are fitted at 1 day.
- **One difference**: each simulated market is its own event, so clustering by event changes
  nothing. Every market is independent.
- `real_kalshi.json` holds the study's published Kalshi slopes, copied from its
  `site/data/results.json` at `v1.2.0`, with the source recorded in the file.
- `uv run python analyze.py ../results` writes `slopes_by_horizon.csv`,
  `slopes_by_volume_tercile.csv` and `slopes.md` (tables next to the real numbers).

Tests (`analysis/tests`):
- `test_analysis.py`: on synthetic data generated with a known slope (0.8, 1.0, 1.3), the
  fitted CI contains the true value; the spread filter keeps exactly the study's 10¢; terciles
  split into thirds.
- `test_sanity.py`: runs the simulator on `experiments/sanity.json` (perfectly informed
  traders, no fees, 0.1¢ tick) and requires |b − 1| < 0.1 at every horizon. That tolerance was
  fixed in the plan before the first run.

## Benchmarks (`benchmarks/Benchmarks`)

**BenchmarkDotNet** is the standard .NET benchmarking library. A plain stopwatch loop is
easy to get wrong. The JIT compiler optimises code while it runs, so the first runs are slow;
the garbage collector pauses at random; and the compiler can delete work whose result is
unused. BenchmarkDotNet runs warm-up iterations, repeats the measurement, reports the mean
with an error bar and standard deviation, and counts memory allocated (`[MemoryDiagnoser]`).

- `[Params(10, 100, 1_000)]` reruns the benchmark at each book depth.
- `[GlobalSetup]` runs once: it generates the fixed-seed operation stream, so random-number
  generation isn't timed.
- `[IterationSetup]` builds a fresh book before each measured iteration, and is not timed.
- `[Benchmark(OperationsPerInvoke = 2_000_000)]` tells BenchmarkDotNet the method does 2
  million operations, so it reports time *per operation*.
- The method returns a value so the compiler can't discard the work.

**A mistake worth knowing about:** the first version used a fixed mix of limit orders,
market orders and cancels. That mix added orders faster than it removed them, so every run
grew to about 150,000 resting orders whatever the starting depth, and the "depth" parameter
meant nothing. The fix is a maintenance rule: cancel when the book is above target, add a
passive order when it's below. The cleanup step prints the final resting count (21, 201 and
2,001) to prove it held.

`readonly record struct Operation(...)` is a small value type. Structs are stored inline in
the array rather than as separate heap objects, which suits a big array of tiny records.
