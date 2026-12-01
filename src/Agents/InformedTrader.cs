using PredictionMarkets.Exchange;

namespace PredictionMarkets.Agents;

/// <summary>
/// Knows something about the true probability. At the start of the market it receives one
/// private signal, the true probability plus noise in log-odds:
///     estimate = sigmoid(logit(p) + ε),  ε ~ Normal(0, σ).
/// On each turn it cancels whatever it still has resting, then buys if the market sells
/// below its estimate by more than its threshold (after fees), or sells if the market buys
/// above it by more than the threshold. It uses a limit order at the worst price it would
/// still accept, so it never pays more than its own valuation.
///
/// It also has a position limit. Each trader keeps the same signal all market, so two
/// traders with different signals would otherwise keep trading with each other until one ran
/// out of cash. Real traders cap their risk in one market, and so does this one.
/// </summary>
public sealed class InformedTrader : Agent
{
    private readonly int _threshold;
    private readonly int _size;
    private readonly int _maxPosition;

    public InformedTrader(int id, double activity, double estimate, int threshold, int size, int maxPosition)
        : base(id, activity)
    {
        Estimate = estimate;
        _threshold = threshold;
        _size = size;
        _maxPosition = maxPosition;
    }

    /// <summary>This trader's belief that the market resolves Yes, from 0 to 1.</summary>
    public double Estimate { get; }

    public override string Kind => "informed";

    /// <summary>Draws a noisy private signal of <paramref name="trueProbability"/>.</summary>
    public static double DrawEstimate(double trueProbability, double signalNoise, Random rng) =>
        Probability.Sigmoid(Probability.Logit(trueProbability) + signalNoise * Probability.StandardNormal(rng));

    public override void Act(MarketAccess market, Random rng)
    {
        market.CancelAll();
        double value = Estimate * Prices.Payout; // what a contract is worth to this trader, in tenths of a cent

        int canBuy = Math.Min(_size, _maxPosition - market.Position);
        int? highestBuy = HighestAcceptableBuy(market, value);
        if (canBuy > 0 && highestBuy is int buyLimit && market.BestAsk is int ask && ask <= buyLimit)
        {
            market.BuyLimit(buyLimit, canBuy);
            return;
        }

        int canSell = Math.Min(_size, _maxPosition + market.Position);
        int? lowestSell = LowestAcceptableSell(market, value);
        if (canSell > 0 && lowestSell is int sellLimit && market.BestBid is int bid && bid >= sellLimit)
        {
            market.SellLimit(sellLimit, canSell);
        }
    }

    /// <summary>Highest price where value − price − fee is still at least the threshold.</summary>
    private int? HighestAcceptableBuy(MarketAccess market, double value)
    {
        for (int price = market.FloorToTick(value - _threshold); price >= Prices.Min; price -= market.Rules.TickSize)
        {
            if (value - price - FeeInTenths(market, price) >= _threshold)
            {
                return price;
            }
        }

        return null;
    }

    /// <summary>Lowest price where price − fee − value is still at least the threshold.</summary>
    private int? LowestAcceptableSell(MarketAccess market, double value)
    {
        for (int price = market.CeilingToTick(value + _threshold); price <= Prices.Max; price += market.Rules.TickSize)
        {
            if (price - FeeInTenths(market, price) - value >= _threshold)
            {
                return price;
            }
        }

        return null;
    }

    private static double FeeInTenths(MarketAccess market, int price) =>
        (double)market.Rules.TakerFeeCents(price, 1) * Prices.PerCent;
}
