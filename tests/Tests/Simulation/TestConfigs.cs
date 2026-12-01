using PredictionMarkets.Simulation;

namespace PredictionMarkets.Tests.Simulation;

/// <summary>A small, fast configuration for tests: the baseline's shape, fewer markets and steps.</summary>
internal static class TestConfigs
{
    public static SimulationConfig Small(int markets = 6, int seed = 7, bool fees = true, decimal tick = 1m, double longshotShare = 0.2) => new()
    {
        Name = "test",
        Description = "small test run",
        Seed = seed,
        Markets = markets,
        Steps = 600,
        Horizons = new Dictionary<string, int> { ["early"] = 300, ["late"] = 10 },
        TrueProbability = new ProbabilityRange(0.01, 0.99),
        Exchange = new ExchangeSettings(tick, fees),
        Informed = new InformedSettings(Count: 5, SignalNoise: 0.5, ThresholdCents: 3, Size: 10, MaxPosition: 1000, Activity: 0.2, CashCents: 100_000m),
        Noise = new NoiseSettings(Count: 20, MinSize: 1, MaxSize: 5, Activity: 0.1, LongshotShare: longshotShare, LongshotLean: 0.75, CashCents: 100_000m),
        Makers = new MakerSettings(Count: 2, HalfSpreadCents: 2, Size: 10, SkewCentsPerContract: 0.1, WidenCentsPerContract: 0.05,
            InventoryLimit: 100, ReferenceWeight: 0.2, Activity: 0.5, CashCents: 100_000m),
    };
}
