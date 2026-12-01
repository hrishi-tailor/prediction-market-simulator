using PredictionMarkets.Exchange;

namespace PredictionMarkets.Agents;

/// <summary>
/// Trades for reasons unrelated to the outcome: on each turn it sends a market order of
/// random size. An ordinary noise trader buys or sells with equal chance.
///
/// A longshot-preferring noise trader instead buys whichever side is cheap (priced under
/// 50¢) with probability <c>longshotLean</c>. Buying Yes when Yes is cheap is a buy order;
/// buying No when No is cheap is a sell order on the Yes book. Crossing the spread to buy
/// cheap contracts more often than chance is how these traders overpay for longshots.
/// </summary>
public sealed class NoiseTrader : Agent
{
    private readonly int _minSize;
    private readonly int _maxSize;
    private readonly double _longshotLean;

    public NoiseTrader(int id, double activity, int minSize, int maxSize, bool prefersLongshots, double longshotLean)
        : base(id, activity)
    {
        _minSize = minSize;
        _maxSize = maxSize;
        PrefersLongshots = prefersLongshots;
        _longshotLean = longshotLean;
    }

    public bool PrefersLongshots { get; }

    public override string Kind => PrefersLongshots ? "noise-longshot" : "noise";

    public override void Act(MarketAccess market, Random rng)
    {
        int quantity = rng.Next(_minSize, _maxSize + 1);
        Side side = ChooseSide(market, rng);
        if (side == Side.Buy)
        {
            market.BuyMarket(quantity);
        }
        else
        {
            market.SellMarket(quantity);
        }
    }

    private Side ChooseSide(MarketAccess market, Random rng)
    {
        double draw = rng.NextDouble();
        double? mid = market.Midpoint;
        if (!PrefersLongshots || mid is null || mid == Prices.Payout / 2)
        {
            return draw < 0.5 ? Side.Buy : Side.Sell;
        }

        // The cheap side: Yes if the Yes price is under 50¢, otherwise No (a sell of Yes).
        Side buyTheCheapSide = mid < Prices.Payout / 2 ? Side.Buy : Side.Sell;
        Side buyTheDearSide = buyTheCheapSide == Side.Buy ? Side.Sell : Side.Buy;
        return draw < _longshotLean ? buyTheCheapSide : buyTheDearSide;
    }
}
