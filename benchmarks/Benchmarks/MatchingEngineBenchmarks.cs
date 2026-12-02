using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using PredictionMarkets.Exchange;

namespace PredictionMarkets.Benchmarks;

/// <summary>
/// Throughput of the matching engine: how many orders per second it processes at a given
/// book depth.
///
/// Each iteration starts from a fresh book holding <see cref="Depth"/> resting orders per side
/// (spread over ten price levels on each side of 50¢), then processes the same fixed-seed
/// stream of 2,000,000 operations:
///   20% market orders (1–20 contracts),
///   10% limit orders priced to cross the spread,
///   70% "book maintenance": if more than 2 × Depth orders are resting, cancel a random one;
///       otherwise add a passive limit order at 40–49¢ (bids) or 51–60¢ (asks).
/// The maintenance rule keeps the book near its target depth throughout, so the three depth
/// settings measure genuinely different books. The cleanup step prints the resting-order count
/// at the end of each iteration as a check. Events go to a null sink (this measures matching,
/// not logging), and building the starting book is excluded from the timing.
/// </summary>
[SimpleJob(RunStrategy.Monitoring, warmupCount: 5, iterationCount: 20)]
[MemoryDiagnoser]
public class MatchingEngineBenchmarks
{
    public const int Operations = 2_000_000;
    private const int Traders = 50;

    private Operation[] _operations = Array.Empty<Operation>();
    private MatchingEngine _engine = null!;
    private List<(int Agent, long Order)> _resting = null!;

    [Params(10, 100, 1_000)]
    public int Depth { get; set; }

    [GlobalSetup]
    public void GenerateOperations()
    {
        var rng = new Random(20261201);
        _operations = new Operation[Operations];
        for (int i = 0; i < Operations; i++)
        {
            double draw = rng.NextDouble();
            OperationKind kind = draw < 0.2 ? OperationKind.Market : draw < 0.3 ? OperationKind.CrossingLimit : OperationKind.Maintain;
            Side side = rng.Next(2) == 0 ? Side.Buy : Side.Sell;
            int cents = kind == OperationKind.CrossingLimit
                ? (side == Side.Buy ? 55 : 45)
                : (side == Side.Buy ? rng.Next(40, 50) : rng.Next(51, 61));
            _operations[i] = new Operation(kind, rng.Next(1, Traders + 1), side, cents * Prices.PerCent, rng.Next(1, 21), rng.NextDouble());
        }
    }

    [IterationSetup]
    public void BuildBook()
    {
        _engine = new MatchingEngine(new ExchangeRules(), NullEventSink.Instance);
        for (int agent = 1; agent <= Traders + 1; agent++)
        {
            _engine.OpenAccount(agent, 1_000_000_000m);
        }

        _resting = new List<(int, long)>(Depth * 4);
        int seeder = Traders + 1; // a separate account, so seeded orders never self-trade
        for (int i = 0; i < Depth; i++)
        {
            int level = i % 10;
            AddResting(seeder, _engine.SubmitLimit(seeder, Side.Buy, (49 - level) * Prices.PerCent, 10));
            AddResting(seeder, _engine.SubmitLimit(seeder, Side.Sell, (51 + level) * Prices.PerCent, 10));
        }
    }

    [IterationCleanup]
    public void ReportFinalDepth() =>
        Console.WriteLine($"// Depth {Depth}: {_engine.Book.OrderCount} resting orders after the stream");

    [Benchmark(OperationsPerInvoke = Operations)]
    public long ProcessOrders()
    {
        long filled = 0;
        int target = 2 * Depth; // both sides together
        foreach (Operation op in _operations)
        {
            switch (op.Kind)
            {
                case OperationKind.Market:
                    filled += _engine.SubmitMarket(op.Agent, op.Side, op.Quantity).FilledQuantity;
                    break;
                case OperationKind.Maintain when _engine.Book.OrderCount > target && _resting.Count > 0:
                    int index = (int)(op.Pick * _resting.Count);
                    (int agent, long order) = _resting[index];
                    _resting[index] = _resting[^1]; // swap-remove keeps this O(1)
                    _resting.RemoveAt(_resting.Count - 1);
                    _engine.Cancel(agent, order); // false if it already filled
                    break;
                default: // a crossing limit order, or a passive one that tops the book up
                    SubmitResult result = _engine.SubmitLimit(op.Agent, op.Side, op.Price, op.Quantity);
                    filled += result.FilledQuantity;
                    AddResting(op.Agent, result);
                    break;
            }
        }

        return filled; // returned so the work can't be optimised away
    }

    private void AddResting(int agent, SubmitResult result)
    {
        if (result.RestingQuantity > 0)
        {
            _resting.Add((agent, result.OrderId!.Value));
        }
    }

    private enum OperationKind
    {
        Market,
        CrossingLimit,
        Maintain,
    }

    private readonly record struct Operation(OperationKind Kind, int Agent, Side Side, int Price, int Quantity, double Pick);
}
