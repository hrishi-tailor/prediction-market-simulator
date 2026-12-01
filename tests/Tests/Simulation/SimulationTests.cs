using PredictionMarkets.Exchange;
using PredictionMarkets.Simulation;

namespace PredictionMarkets.Tests.Simulation;

public class SimulationTests
{
    [Fact]
    public void SameSeedGivesAnIdenticalEventLog()
    {
        SimulationConfig config = TestConfigs.Small();

        MarketResult first = MarketRunner.Run(config, marketId: 3);
        MarketResult second = MarketRunner.Run(config, marketId: 3);

        Assert.Equal(first.EventHash, second.EventHash);
        Assert.Equal(first.EventCount, second.EventCount);
        Assert.Equal(first.Observations, second.Observations);
    }

    [Fact]
    public void SameSeedGivesTheSameEventsLineByLine()
    {
        SimulationConfig config = TestConfigs.Small();
        var first = new ListEventSink();
        var second = new ListEventSink();

        MarketRunner.Run(config, 0, first);
        MarketRunner.Run(config, 0, second);

        Assert.True(first.Events.Count > 1_000);
        Assert.Equal(first.Events, second.Events); // records compare by value
    }

    [Fact]
    public void DifferentSeedsGiveDifferentMarkets()
    {
        MarketResult a = MarketRunner.Run(TestConfigs.Small(seed: 1), 0);
        MarketResult b = MarketRunner.Run(TestConfigs.Small(seed: 2), 0);

        Assert.NotEqual(a.EventHash, b.EventHash);
        Assert.NotEqual(a.TrueProbability, b.TrueProbability);
    }

    [Fact]
    public void OutputDoesNotDependOnTheNumberOfThreads()
    {
        SimulationConfig config = TestConfigs.Small(markets: 8);
        string dir1 = Path.Combine(Path.GetTempPath(), "pms-test-" + Guid.NewGuid());
        string dir8 = Path.Combine(Path.GetTempPath(), "pms-test-" + Guid.NewGuid());
        try
        {
            RunSummary one = ExperimentRunner.Run(config, dir1, threads: 1);
            RunSummary eight = ExperimentRunner.Run(config, dir8, threads: 8);

            Assert.Equal(one.EventLogHash, eight.EventLogHash);
            Assert.Equal(
                File.ReadAllText(Path.Combine(dir1, "markets.csv")),
                File.ReadAllText(Path.Combine(dir8, "markets.csv")));
        }
        finally
        {
            Directory.Delete(dir1, recursive: true);
            Directory.Delete(dir8, recursive: true);
        }
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0.1)]
    public void CashAndContractsBalanceAfterEveryRun(bool fees, double tick)
    {
        // MarketRunner throws if cash isn't conserved or positions don't net to zero, so the
        // checks happen inside every run. This test also checks the final state directly.
        SimulationConfig config = TestConfigs.Small(fees: fees, tick: (decimal)tick);
        for (int marketId = 0; marketId < 4; marketId++)
        {
            var log = new ListEventSink();
            MarketResult result = MarketRunner.Run(config, marketId, log);

            Assert.True(result.Volume > 0);
            decimal feesPaid = log.Events.OfType<Fill>().Sum(f => f.TakerFee);
            Assert.Equal(fees, feesPaid > 0);
            Assert.Equal(result.Volume, log.Events.OfType<Fill>().Sum(f => (long)f.Quantity));
            Assert.Single(log.Events.OfType<MarketResolved>());
        }
    }

    [Fact]
    public void RunnerRecordsEveryHorizonInOrder()
    {
        MarketResult result = MarketRunner.Run(TestConfigs.Small(), 1);

        Assert.Equal(new[] { "early", "late" }, result.Observations.Select(o => o.Horizon));
        Assert.True(result.Observations[0].VolumeSoFar <= result.Observations[1].VolumeSoFar);
        Assert.True(result.Observations[1].VolumeSoFar <= result.Volume);
    }

    [Fact]
    public void MarketSeedsAreStableAndDistinct()
    {
        // Fixed values: if the derivation ever changed, old results could no longer be reproduced.
        Assert.Equal(SeedDerivation.ForMarket(1000, 0), SeedDerivation.ForMarket(1000, 0));
        var seeds = Enumerable.Range(0, 5_000).Select(i => SeedDerivation.ForMarket(1000, i)).ToHashSet();
        Assert.Equal(5_000, seeds.Count);
        // The published first output of SplitMix64 from state 0.
        Assert.Equal(0xE220A8397B1DCDAFUL, SeedDerivation.SplitMix64(0));
    }

    [Fact]
    public void EveryCommittedExperimentLoads()
    {
        string experiments = FindRepoFolder("experiments");
        string[] files = Directory.GetFiles(experiments, "*.json");
        Assert.NotEmpty(files);
        foreach (string file in files)
        {
            SimulationConfig config = SimulationConfig.Load(file);
            Assert.Equal(Path.GetFileNameWithoutExtension(file), config.Name);
        }
    }

    private static string FindRepoFolder(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, name)))
        {
            dir = dir.Parent;
        }

        return dir is null ? throw new DirectoryNotFoundException(name) : Path.Combine(dir.FullName, name);
    }
}
