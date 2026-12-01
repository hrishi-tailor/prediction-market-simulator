namespace PredictionMarkets.Exchange;

/// <summary>Whether an order buys or sells Yes contracts.</summary>
public enum Side
{
    Buy,
    Sell,
}

/// <summary>A limit order may rest on the book; a market order only takes what is there.</summary>
public enum OrderType
{
    Limit,
    Market,
}

/// <summary>Why the exchange refused an order.</summary>
public enum RejectReason
{
    InvalidQuantity,
    PriceOutOfRange,
    PriceOffTick,
    InsufficientFunds,
    UnknownAgent,
}

/// <summary>Why an order (or what was left of it) left the book without filling.</summary>
public enum CancelReason
{
    /// <summary>The owner asked for it.</summary>
    Requested,

    /// <summary>A market order ran out of liquidity; the rest is cancelled, never rested.</summary>
    MarketOrderUnfilled,

    /// <summary>The owner's new order would have traded with it, so the resting order goes.</summary>
    SelfTrade,

    /// <summary>The market resolved while the order was still resting.</summary>
    MarketClosed,
}
