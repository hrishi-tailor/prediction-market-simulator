namespace PredictionMarkets.Exchange;

/// <summary>
/// The rules one market runs under. A positional record: the compiler writes the
/// constructor, read-only properties, equality and ToString.
/// </summary>
/// <param name="TickSize">Price increment in tenths of a cent: 10 is 1¢ (Kalshi's tick), 1 is 0.1¢.</param>
/// <param name="FeesEnabled">Whether takers pay the Kalshi fee.</param>
public sealed record ExchangeRules(int TickSize = Prices.PerCent, bool FeesEnabled = true)
{
    public bool IsValidPrice(int price) =>
        price >= Prices.Min && price <= Prices.Max && price % TickSize == 0;

    public decimal TakerFeeCents(int price, int quantity) =>
        FeesEnabled ? KalshiFee.PerContractCents(price) * quantity : 0m;
}
