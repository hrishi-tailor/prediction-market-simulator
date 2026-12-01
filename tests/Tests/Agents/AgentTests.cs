using PredictionMarkets.Agents;
using PredictionMarkets.Exchange;

namespace PredictionMarkets.Tests.Agents;

public class AgentTests
{
    // Agent 1 is the agent under test; agent 2 provides the other side.
    private static (MatchingEngine Engine, ListEventSink Log) Market(bool fees = false, int tick = 10)
    {
        var log = new ListEventSink();
        var engine = new MatchingEngine(new ExchangeRules(tick, fees), log);
        engine.OpenAccount(1, 1_000_000m);
        engine.OpenAccount(2, 1_000_000m);
        return (engine, log);
    }

    private static InformedTrader Informed(double estimate, int thresholdTenths = 30, int maxPosition = 1000) =>
        new(1, activity: 1, estimate, thresholdTenths, size: 10, maxPosition);

    [Fact]
    public void InformedTraderBuysWhenTheAskIsWellBelowItsEstimate()
    {
        var (engine, log) = Market();
        engine.SubmitLimit(2, Side.Sell, 500, 20); // ask 50¢

        Informed(0.60).Act(new MarketAccess(engine, 1), new Random(1));

        Fill fill = Assert.Single(log.Events.OfType<Fill>());
        Assert.Equal(1, fill.TakerAgentId);
        Assert.Equal(10, fill.Quantity);
    }

    [Fact]
    public void InformedTraderStaysOutInsideItsThreshold()
    {
        var (engine, log) = Market();
        engine.SubmitLimit(2, Side.Sell, 580, 20); // ask 58¢, only 2¢ below a 60¢ estimate
        engine.SubmitLimit(2, Side.Buy, 620, 20); // bid 62¢, only 2¢ above it

        Informed(0.60).Act(new MarketAccess(engine, 1), new Random(1));

        Assert.Empty(log.Events.OfType<Fill>());
    }

    [Fact]
    public void InformedTraderSellsWhenTheBidIsWellAboveItsEstimate()
    {
        var (engine, log) = Market();
        engine.SubmitLimit(2, Side.Buy, 300, 20);

        Informed(0.20).Act(new MarketAccess(engine, 1), new Random(1));

        Assert.Equal(Side.Sell, Assert.Single(log.Events.OfType<Fill>()).TakerSide);
    }

    [Fact]
    public void FeesCanRemoveTheInformedTradersEdge()
    {
        // 60¢ estimate, ask 56.5¢ on a 0.1¢ tick: an edge of 3.5¢ without fees, but the fee at
        // 56.5¢ is about 1.72¢, leaving 1.78¢, under the 3¢ threshold.
        var (noFee, noFeeLog) = Market(fees: false, tick: 1);
        noFee.SubmitLimit(2, Side.Sell, 565, 20);
        Informed(0.60).Act(new MarketAccess(noFee, 1), new Random(1));
        Assert.Single(noFeeLog.Events.OfType<Fill>());

        var (withFee, withFeeLog) = Market(fees: true, tick: 1);
        withFee.SubmitLimit(2, Side.Sell, 565, 20);
        Informed(0.60).Act(new MarketAccess(withFee, 1), new Random(1));
        Assert.Empty(withFeeLog.Events.OfType<Fill>());
    }

    [Fact]
    public void InformedTraderRespectsItsPositionLimit()
    {
        var (engine, log) = Market();
        engine.SubmitLimit(2, Side.Sell, 400, 100);
        var trader = Informed(0.60, maxPosition: 15);
        var access = new MarketAccess(engine, 1);

        trader.Act(access, new Random(1));
        trader.Act(access, new Random(1));
        trader.Act(access, new Random(1));

        Assert.Equal(15, engine.GetAccount(1).Position);
    }

    [Fact]
    public void DrawnEstimatesAreCentredOnTheTruthInLogOdds()
    {
        var rng = new Random(5);
        double meanLogOdds = Enumerable.Range(0, 20_000)
            .Select(_ => Probability.Logit(InformedTrader.DrawEstimate(0.3, 0.5, rng)))
            .Average();

        Assert.Equal(Probability.Logit(0.3), meanLogOdds, precision: 1);
        Assert.Equal(0.3, InformedTrader.DrawEstimate(0.3, 0.0, rng), precision: 12);
    }

    [Theory]
    [InlineData(200, Side.Buy)]  // Yes is cheap: buying the longshot means buying Yes
    [InlineData(800, Side.Sell)] // No is cheap: buying No means selling Yes
    public void LongshotNoiseTradersMostlyBuyTheCheapSide(int mid, Side expected)
    {
        var (engine, log) = Market();
        var trader = new NoiseTrader(1, 1, minSize: 1, maxSize: 1, prefersLongshots: true, longshotLean: 0.75);
        var access = new MarketAccess(engine, 1);
        var rng = new Random(3);

        // Agent 2 keeps one contract on each side so the midpoint stays put.
        for (int i = 0; i < 4_000; i++)
        {
            engine.SubmitLimit(2, Side.Sell, mid + 10, 1);
            engine.SubmitLimit(2, Side.Buy, mid - 10, 1);
            trader.Act(access, rng);
        }

        double share = log.Events.OfType<Fill>().Count(f => f.TakerAgentId == 1 && f.TakerSide == expected)
            / (double)log.Events.OfType<Fill>().Count(f => f.TakerAgentId == 1);
        Assert.InRange(share, 0.72, 0.78);
    }

    [Fact]
    public void OrdinaryNoiseTradersBuyAndSellEqually()
    {
        var (engine, log) = Market();
        var trader = new NoiseTrader(1, 1, minSize: 1, maxSize: 1, prefersLongshots: false, longshotLean: 0.75);
        var access = new MarketAccess(engine, 1);
        var rng = new Random(3);
        for (int i = 0; i < 4_000; i++)
        {
            engine.SubmitLimit(2, Side.Sell, 210, 1);
            engine.SubmitLimit(2, Side.Buy, 190, 1);
            trader.Act(access, rng);
        }

        var fills = log.Events.OfType<Fill>().Where(f => f.TakerAgentId == 1).ToList();
        Assert.InRange(fills.Count(f => f.TakerSide == Side.Buy) / (double)fills.Count, 0.47, 0.53);
    }

    [Fact]
    public void MarketMakerQuotesAroundFiftyCentsAtFirst()
    {
        var (engine, _) = Market();
        var maker = new MarketMaker(1, 1, new MarketMakerSettings(20, 10, 1, 0.5, 100, 0.2));

        maker.Act(new MarketAccess(engine, 1), new Random(1));

        Assert.Equal(480, engine.Book.BestBid);
        Assert.Equal(520, engine.Book.BestAsk);
        Assert.Equal(2, engine.Book.OrderCount);
    }

    [Fact]
    public void MarketMakerSkewsAndWidensWithInventoryAndReplacesOldQuotes()
    {
        var (engine, _) = Market();
        var maker = new MarketMaker(1, 1, new MarketMakerSettings(20, 10, 1, 0.5, 100, 0.0));
        var access = new MarketAccess(engine, 1);
        maker.Act(access, new Random(1));
        engine.SubmitMarket(2, Side.Sell, 10); // maker buys 10 at 48¢: inventory +10

        maker.Act(access, new Random(1));

        // Centre 50¢ − 10 × 0.1¢ = 49¢; half-spread 2¢ + 10 × 0.05¢ = 2.5¢.
        Assert.Equal(460, engine.Book.BestBid); // floor(46.5¢) to a 1¢ tick
        Assert.Equal(520, engine.Book.BestAsk); // ceiling(51.5¢)
        Assert.Equal(2, engine.Book.OrderCount); // the old quotes were cancelled
    }

    [Fact]
    public void MarketMakerStopsBuyingAtItsInventoryLimit()
    {
        var (engine, _) = Market();
        var maker = new MarketMaker(1, 1, new MarketMakerSettings(20, 10, 0, 0, 10, 0.0));
        var access = new MarketAccess(engine, 1);
        maker.Act(access, new Random(1));
        engine.SubmitMarket(2, Side.Sell, 10);

        maker.Act(access, new Random(1));

        Assert.Null(engine.Book.BestBid);
        Assert.NotNull(engine.Book.BestAsk);
    }
}
