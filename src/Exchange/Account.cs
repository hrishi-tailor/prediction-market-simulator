namespace PredictionMarkets.Exchange;

/// <summary>
/// One trader's balance at the exchange. Cash is in cents and uses <c>decimal</c>, which
/// is exact in base 10, so fees of fractions of a cent never introduce rounding error and
/// the conservation tests can demand exact equality.
/// </summary>
public sealed class Account
{
    public Account(int agentId, decimal cash)
    {
        AgentId = agentId;
        Cash = cash;
    }

    public int AgentId { get; }

    /// <summary>Cash in cents.</summary>
    public decimal Cash { get; internal set; }

    /// <summary>
    /// Signed Yes contracts. Negative means short Yes, which is the same as holding No:
    /// it pays out nothing if Yes and keeps the sale proceeds if No.
    /// </summary>
    public int Position { get; internal set; }

    // Totals over this account's resting orders, kept up to date so the risk check is cheap.
    internal int OpenBuyQuantity { get; set; }
    internal long OpenBuyNotional { get; set; } // sum of quantity × price
    internal int OpenSellQuantity { get; set; }
    internal long OpenSellNotional { get; set; }
}
