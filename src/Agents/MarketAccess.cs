using PredictionMarkets.Exchange;

namespace PredictionMarkets.Agents;

/// <summary>
/// What one agent can see and do in one market. Agents never get the engine itself: they
/// can read prices and their own account, and place or cancel their own orders. This keeps
/// strategies from reaching into other traders' accounts or the true probability.
/// </summary>
public sealed class MarketAccess
{
    private readonly MatchingEngine _engine;
    private readonly List<long> _restingOrderIds = new();

    public MarketAccess(MatchingEngine engine, int agentId)
    {
        _engine = engine;
        AgentId = agentId;
    }

    public int AgentId { get; }

    public int? BestBid => _engine.Book.BestBid;

    public int? BestAsk => _engine.Book.BestAsk;

    public int? LastTradePrice => _engine.LastTradePrice;

    /// <summary>Bid/ask midpoint in tenths of a cent, or null if either side is empty.</summary>
    public double? Midpoint => BestBid is int bid && BestAsk is int ask ? (bid + ask) / 2.0 : null;

    public int Position => _engine.GetAccount(AgentId).Position;

    public ExchangeRules Rules => _engine.Rules;

    public SubmitResult BuyLimit(int price, int quantity) => Track(_engine.SubmitLimit(AgentId, Side.Buy, price, quantity));

    public SubmitResult SellLimit(int price, int quantity) => Track(_engine.SubmitLimit(AgentId, Side.Sell, price, quantity));

    public SubmitResult BuyMarket(int quantity) => _engine.SubmitMarket(AgentId, Side.Buy, quantity);

    public SubmitResult SellMarket(int quantity) => _engine.SubmitMarket(AgentId, Side.Sell, quantity);

    /// <summary>Cancels every order this agent still has resting.</summary>
    public void CancelAll()
    {
        foreach (long orderId in _restingOrderIds)
        {
            _engine.Cancel(AgentId, orderId); // false if it already filled, which is fine
        }

        _restingOrderIds.Clear();
    }

    /// <summary>Rounds a price down onto the tick grid and into the valid range.</summary>
    public int FloorToTick(double price) => ClampToRange((int)Math.Floor(price / Rules.TickSize) * Rules.TickSize);

    /// <summary>Rounds a price up onto the tick grid and into the valid range.</summary>
    public int CeilingToTick(double price) => ClampToRange((int)Math.Ceiling(price / Rules.TickSize) * Rules.TickSize);

    private static int ClampToRange(int price) => Math.Clamp(price, Prices.Min, Prices.Max);

    private SubmitResult Track(SubmitResult result)
    {
        if (result.RestingQuantity > 0)
        {
            _restingOrderIds.Add(result.OrderId!.Value);
        }

        return result;
    }
}
