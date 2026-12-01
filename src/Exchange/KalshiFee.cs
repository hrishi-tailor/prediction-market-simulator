namespace PredictionMarkets.Exchange;

/// <summary>
/// Kalshi's taker fee, ported from <c>pmcal.models.kalshi_taker_fee</c> in the calibration
/// study: 0.07 · P · (1 − P) dollars per contract, where P is the price in dollars.
/// Like the study, this is the large-order rate: Kalshi also rounds each order's fee up to
/// the next cent, which this ignores.
/// </summary>
public static class KalshiFee
{
    /// <summary>Fee rate in the formula above.</summary>
    public const decimal Rate = 0.07m;

    /// <summary>Taker fee in cents for one contract traded at <paramref name="price"/>.</summary>
    public static decimal PerContractCents(int price)
    {
        decimal p = price / (decimal)Prices.Payout; // price in dollars, 0 to 1
        decimal feeDollars = Rate * p * (1 - p);
        return feeDollars * 100;
    }
}
