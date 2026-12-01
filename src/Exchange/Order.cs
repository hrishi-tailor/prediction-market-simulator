namespace PredictionMarkets.Exchange;

/// <summary>
/// An order resting on the book. It is a class rather than a struct because the book and
/// the cancel index both refer to the same order, and fills change its remaining quantity.
/// </summary>
public sealed class Order
{
    public Order(long id, int agentId, Side side, int price, int quantity)
    {
        Id = id;
        AgentId = agentId;
        Side = side;
        Price = price;
        Quantity = quantity;
        Remaining = quantity;
    }

    public long Id { get; }
    public int AgentId { get; }
    public Side Side { get; }

    /// <summary>Limit price in tenths of a cent.</summary>
    public int Price { get; }

    /// <summary>Contracts originally asked for.</summary>
    public int Quantity { get; }

    /// <summary>Contracts still unfilled. Only the exchange may change it.</summary>
    public int Remaining { get; internal set; }
}
