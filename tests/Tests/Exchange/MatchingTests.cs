using PredictionMarkets.Exchange;
using static PredictionMarkets.Tests.Exchange.EngineFixture;

namespace PredictionMarkets.Tests.Exchange;

public class MatchingTests
{
    [Fact]
    public void BetterPriceFillsFirst()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(42), 5);
        engine.SubmitLimit(2, Side.Sell, Cents(41), 5);

        engine.SubmitLimit(3, Side.Buy, Cents(42), 5);

        Fill fill = Assert.Single(log.Events.OfType<Fill>());
        Assert.Equal(2, fill.MakerAgentId);
        Assert.Equal(Cents(41), fill.Price);
    }

    [Fact]
    public void EarlierOrderFillsFirstAtTheSamePrice()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(40), 5);
        engine.SubmitLimit(2, Side.Sell, Cents(40), 5);

        engine.SubmitLimit(3, Side.Buy, Cents(40), 7);

        var fills = log.Events.OfType<Fill>().ToList();
        Assert.Equal(new[] { 1, 2 }, fills.Select(f => f.MakerAgentId));
        Assert.Equal(new[] { 5, 2 }, fills.Select(f => f.Quantity));
    }

    [Fact]
    public void TradeHappensAtTheRestingOrdersPrice()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Buy, Cents(55), 3);

        engine.SubmitLimit(2, Side.Sell, Cents(50), 3);

        Assert.Equal(Cents(55), Assert.Single(log.Events.OfType<Fill>()).Price);
    }

    [Fact]
    public void PartialFillLeavesTheRestAtTheFrontOfTheQueue()
    {
        var (engine, _) = Create();
        long first = engine.SubmitLimit(1, Side.Sell, Cents(60), 10).OrderId!.Value;
        engine.SubmitLimit(2, Side.Sell, Cents(60), 10);

        SubmitResult result = engine.SubmitLimit(3, Side.Buy, Cents(60), 4);

        Assert.Equal(4, result.FilledQuantity);
        Assert.Equal(0, result.RestingQuantity);
        Order front = engine.Book.PeekBest(Side.Sell)!;
        Assert.Equal(first, front.Id);
        Assert.Equal(6, front.Remaining);
        Assert.Equal(16, engine.Book.QuantityAt(Side.Sell, Cents(60)));
    }

    [Fact]
    public void UnfilledPartOfALimitOrderRests()
    {
        var (engine, _) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(30), 2);

        SubmitResult result = engine.SubmitLimit(2, Side.Buy, Cents(31), 5);

        Assert.Equal(2, result.FilledQuantity);
        Assert.Equal(3, result.RestingQuantity);
        Assert.Equal(Cents(31), engine.Book.BestBid);
        Assert.Null(engine.Book.BestAsk);
    }

    [Fact]
    public void MarketOrderSweepsSeveralLevels()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(40), 3);
        engine.SubmitLimit(2, Side.Sell, Cents(41), 5);
        engine.SubmitLimit(1, Side.Sell, Cents(43), 2);

        SubmitResult result = engine.SubmitMarket(3, Side.Buy, 9);

        Assert.Equal(9, result.FilledQuantity);
        var fills = log.Events.OfType<Fill>().ToList();
        Assert.Equal(new[] { Cents(40), Cents(41), Cents(43) }, fills.Select(f => f.Price));
        Assert.Equal(new[] { 3, 5, 1 }, fills.Select(f => f.Quantity));
        Assert.Equal(Cents(43), engine.Book.BestAsk);
        Assert.Equal(1, engine.Book.QuantityAt(Side.Sell, Cents(43)));
        Assert.Equal(Cents(43), engine.LastTradePrice);
        Assert.Equal(9, engine.Volume);
    }

    [Fact]
    public void MarketOrderNeverRestsAndCancelsWhatItCannotFill()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Buy, Cents(20), 2);

        SubmitResult result = engine.SubmitMarket(2, Side.Sell, 5);

        Assert.Equal(2, result.FilledQuantity);
        Assert.Equal(0, result.RestingQuantity);
        Assert.Equal(0, engine.Book.OrderCount);
        Cancelled cancel = Assert.Single(log.Events.OfType<Cancelled>());
        Assert.Equal(3, cancel.Quantity);
        Assert.Equal(CancelReason.MarketOrderUnfilled, cancel.Reason);
    }

    [Fact]
    public void MarketOrderOnAnEmptyBookFillsNothing()
    {
        var (engine, _) = Create();

        SubmitResult result = engine.SubmitMarket(1, Side.Buy, 5);

        Assert.True(result.Accepted);
        Assert.Equal(0, result.FilledQuantity);
        Assert.Equal(0, engine.Book.OrderCount);
    }

    [Fact]
    public void CancelRemovesTheOrderAndUpdatesTheBestPrice()
    {
        var (engine, log) = Create();
        long best = engine.SubmitLimit(1, Side.Buy, Cents(50), 5).OrderId!.Value;
        engine.SubmitLimit(2, Side.Buy, Cents(48), 5);

        Assert.True(engine.Cancel(1, best));

        Assert.Equal(Cents(48), engine.Book.BestBid);
        Assert.Null(engine.Book.Find(best));
        Assert.Equal(CancelReason.Requested, Assert.Single(log.Events.OfType<Cancelled>()).Reason);
    }

    [Fact]
    public void CancelAPartiallyFilledOrderRemovesOnlyWhatIsLeft()
    {
        var (engine, log) = Create();
        long id = engine.SubmitLimit(1, Side.Sell, Cents(70), 10).OrderId!.Value;
        engine.SubmitMarket(2, Side.Buy, 4);

        Assert.True(engine.Cancel(1, id));

        Assert.Equal(6, Assert.Single(log.Events.OfType<Cancelled>()).Quantity);
        Assert.Equal(0, engine.Book.OrderCount);
        Assert.Equal(-4, engine.GetAccount(1).Position);
    }

    [Fact]
    public void CancelFromTheMiddleOfAQueueKeepsTimePriority()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(40), 1);
        long middle = engine.SubmitLimit(2, Side.Sell, Cents(40), 1).OrderId!.Value;
        engine.SubmitLimit(3, Side.Sell, Cents(40), 1);

        engine.Cancel(2, middle);
        engine.SubmitMarket(4, Side.Buy, 2);

        Assert.Equal(new[] { 1, 3 }, log.Events.OfType<Fill>().Select(f => f.MakerAgentId));
    }

    [Fact]
    public void CannotCancelSomeoneElsesOrderOrAMissingOne()
    {
        var (engine, _) = Create();
        long id = engine.SubmitLimit(1, Side.Buy, Cents(50), 5).OrderId!.Value;

        Assert.False(engine.Cancel(2, id));
        Assert.False(engine.Cancel(1, 999));
        Assert.NotNull(engine.Book.Find(id));
    }

    [Fact]
    public void SelfTradeCancelsTheRestingOrder()
    {
        var (engine, log) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(45), 5);
        engine.SubmitLimit(2, Side.Sell, Cents(46), 5);

        engine.SubmitLimit(1, Side.Buy, Cents(46), 3);

        Assert.Equal(CancelReason.SelfTrade, Assert.Single(log.Events.OfType<Cancelled>()).Reason);
        Fill fill = Assert.Single(log.Events.OfType<Fill>());
        Assert.Equal(2, fill.MakerAgentId);
        Assert.Equal(0, engine.GetAccount(1).Position + engine.GetAccount(2).Position);
    }

    [Theory]
    [InlineData(455, Prices.PerCent, RejectReason.PriceOffTick)]
    [InlineData(0, Prices.PerCent, RejectReason.PriceOutOfRange)]
    [InlineData(5, 1, RejectReason.PriceOutOfRange)]
    [InlineData(995, 1, RejectReason.PriceOutOfRange)]
    public void InvalidPricesAreRejected(int price, int tickSize, RejectReason expected)
    {
        var (engine, log) = Create(tickSize: tickSize);

        SubmitResult result = engine.SubmitLimit(1, Side.Buy, price, 1);

        Assert.Equal(expected, result.Rejection);
        Assert.Equal(expected, Assert.Single(log.Events.OfType<OrderRejected>()).Reason);
        Assert.Equal(0, engine.Book.OrderCount);
    }

    [Fact]
    public void FinerTickAcceptsSubCentPrices()
    {
        var (engine, _) = Create(tickSize: 1);

        Assert.True(engine.SubmitLimit(1, Side.Buy, 455, 1).Accepted);
        Assert.Equal(455, engine.Book.BestBid);
    }

    [Fact]
    public void ZeroQuantityIsRejected()
    {
        var (engine, _) = Create();

        Assert.Equal(RejectReason.InvalidQuantity, engine.SubmitLimit(1, Side.Buy, Cents(50), 0).Rejection);
    }

    [Fact]
    public void OrderTheTraderCannotCoverIsRejected()
    {
        var log = new ListEventSink();
        var engine = new MatchingEngine(new ExchangeRules(FeesEnabled: false), log);
        engine.OpenAccount(1, 100m); // 100¢

        // Buying 3 at 30¢ risks 90¢: fine. Another 1 at 30¢ would risk 120¢ in total.
        Assert.True(engine.SubmitLimit(1, Side.Buy, Cents(30), 3).Accepted);
        Assert.Equal(RejectReason.InsufficientFunds, engine.SubmitLimit(1, Side.Buy, Cents(30), 1).Rejection);

        // Selling short risks (100¢ − price) if Yes, a separate worst case from the buys.
        // Short 1 at 80¢ risks 20¢; another at 10¢ would bring the Yes-side risk to 110¢.
        Assert.True(engine.SubmitLimit(1, Side.Sell, Cents(80), 1).Accepted);
        Assert.Equal(RejectReason.InsufficientFunds, engine.SubmitLimit(1, Side.Sell, Cents(10), 1).Rejection);
    }

    [Fact]
    public void BookIsNeverCrossedAfterACrossingLimitOrder()
    {
        var (engine, _) = Create();
        engine.SubmitLimit(1, Side.Sell, Cents(50), 5);

        engine.SubmitLimit(2, Side.Buy, Cents(60), 8);

        Assert.Equal(Cents(60), engine.Book.BestBid);
        Assert.Null(engine.Book.BestAsk);
    }

    [Fact]
    public void DepthListsLevelsBestFirst()
    {
        var (engine, _) = Create();
        engine.SubmitLimit(1, Side.Buy, Cents(40), 1);
        engine.SubmitLimit(2, Side.Buy, Cents(45), 2);
        engine.SubmitLimit(3, Side.Buy, Cents(40), 3);

        Assert.Equal(new[] { (Cents(45), 2), (Cents(40), 4) }, engine.Book.Depth(Side.Buy).ToArray());
    }
}
