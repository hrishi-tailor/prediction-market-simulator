namespace PredictionMarkets.Exchange;

/// <summary>
/// Price units and limits. Prices are whole numbers of tenths of a cent, so 1000 is the
/// 100¢ payout of a contract that resolves Yes. Integers make price comparisons exact and
/// let the order book index its price levels with an array.
/// </summary>
public static class Prices
{
    /// <summary>Tenths of a cent in one cent.</summary>
    public const int PerCent = 10;

    /// <summary>What one contract pays if the market resolves Yes (100¢).</summary>
    public const int Payout = 100 * PerCent;

    /// <summary>Lowest price an order may use (1¢).</summary>
    public const int Min = 1 * PerCent;

    /// <summary>Highest price an order may use (99¢).</summary>
    public const int Max = 99 * PerCent;

    /// <summary>Converts a price in tenths of a cent to cents, exactly.</summary>
    public static decimal ToCents(long price) => price / (decimal)PerCent;
}
