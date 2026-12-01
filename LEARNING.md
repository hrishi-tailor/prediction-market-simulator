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
  one-ten-thousandth-of-a-cent leak would fail a test. `decimal` is slower than `double`; the
  benchmarks measure what that costs in throughput.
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
