using PredictionMarkets.Exchange;

namespace PredictionMarkets.Tests.Exchange;

/// <summary>
/// Property tests: throw thousands of random orders and cancels at the engine and check,
/// after every single one, that nothing impossible has happened.
/// </summary>
public class RandomOrderFlowTests
{
    private const int Agents = 12;
    private const decimal StartingCash = 5_000m; // small, so the risk check is exercised

    [Theory]
    [InlineData(1, 10, true)]
    [InlineData(2, 10, false)]
    [InlineData(3, 1, true)]
    [InlineData(4, 1, false)]
    public void InvariantsHoldAfterEveryEvent(int seed, int tickSize, bool fees)
    {
        var rng = new Random(seed);
        var log = new ListEventSink();
        var engine = new MatchingEngine(new ExchangeRules(tickSize, fees), log);
        for (int id = 1; id <= Agents; id++)
        {
            engine.OpenAccount(id, StartingCash);
        }

        var accepted = new List<(int Agent, long Order)>();
        for (int i = 0; i < 20_000; i++)
        {
            int agent = rng.Next(1, Agents + 1);
            double action = rng.NextDouble();
            if (action < 0.15 && accepted.Count > 0)
            {
                var (owner, order) = accepted[rng.Next(accepted.Count)];
                engine.Cancel(owner, order);
            }
            else
            {
                Side side = rng.Next(2) == 0 ? Side.Buy : Side.Sell;
                int quantity = rng.Next(1, 20);
                // Prices cluster around 50¢ so orders cross often, with some off-tick on purpose.
                int price = Math.Clamp(500 + (int)(rng.NextDouble() * 200 - 100), Prices.Min, Prices.Max);
                if (rng.Next(4) != 0)
                {
                    price -= price % tickSize;
                }

                SubmitResult result = action < 0.30
                    ? engine.SubmitMarket(agent, side, quantity)
                    : engine.SubmitLimit(agent, side, price, quantity);
                if (result.RestingQuantity > 0)
                {
                    accepted.Add((agent, result.OrderId!.Value));
                }
            }

            AssertInvariants(engine);
        }

        engine.Resolve(rng.Next(2) == 0);
        AssertInvariants(engine);
        Assert.All(engine.Accounts, a => Assert.True(a.Cash >= 0));

        // Make sure the random flow really exercised the interesting paths.
        Assert.True(log.Events.OfType<Fill>().Count() > 1_000);
        Assert.Contains(log.Events.OfType<OrderRejected>(), r => r.Reason == RejectReason.InsufficientFunds);
        Assert.Contains(log.Events.OfType<Cancelled>(), c => c.Reason == CancelReason.SelfTrade);
        Assert.Contains(log.Events.OfType<Cancelled>(), c => c.Reason == CancelReason.MarketOrderUnfilled);
    }

    private static void AssertInvariants(MatchingEngine engine)
    {
        OrderBook book = engine.Book;

        // Never crossed: the best bid is strictly below the best ask.
        if (book.BestBid is int bid && book.BestAsk is int ask)
        {
            Assert.True(bid < ask, $"crossed book: bid {bid} ask {ask}");
        }

        // Conservation: cash only moves between traders and the fee account; contracts net to zero.
        Assert.Equal(Agents * StartingCash, engine.Accounts.Sum(a => a.Cash) + engine.FeesCollected);
        Assert.Equal(0, engine.Accounts.Sum(a => a.Position));

        // The risk check keeps every balance non-negative.
        Assert.All(engine.Accounts, a => Assert.True(a.Cash >= 0));

        // The cached best prices and level totals agree with the orders actually resting.
        var orders = book.AllOrders().ToList();
        Assert.Equal(orders.Where(o => o.Side == Side.Buy).Select(o => (int?)o.Price).Max(), book.BestBid);
        Assert.Equal(orders.Where(o => o.Side == Side.Sell).Select(o => (int?)o.Price).Min(), book.BestAsk);
        Assert.Equal(orders.Where(o => o.Side == Side.Buy).Sum(o => o.Remaining), book.Depth(Side.Buy).Sum(l => l.Quantity));
        Assert.Equal(orders.Where(o => o.Side == Side.Sell).Sum(o => o.Remaining), book.Depth(Side.Sell).Sum(l => l.Quantity));
        Assert.All(orders, o => Assert.True(o.Remaining > 0));
    }
}
