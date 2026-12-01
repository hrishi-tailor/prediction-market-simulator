using System.Globalization;

namespace PredictionMarkets.Exchange;

/// <summary>
/// Everything that happens at the exchange becomes one of these events. They are records:
/// immutable data with value equality, which suits a log that must never change after the
/// fact. <see cref="Sequence"/> numbers events in order; <see cref="Step"/> is the
/// simulation clock when it happened.
/// </summary>
public abstract record ExchangeEvent(long Sequence, long Step)
{
    /// <summary>One CSV line describing the event. Used by the CSV log and the hash sink.</summary>
    public abstract string ToCsv();

    protected static string Format(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}

public sealed record OrderAccepted(
    long Sequence, long Step, long OrderId, int AgentId, Side Side, OrderType Type, int Price, int Quantity)
    : ExchangeEvent(Sequence, Step)
{
    public override string ToCsv() =>
        $"{Sequence},{Step},accepted,{OrderId},{AgentId},{Side},{Type},{Price},{Quantity},,";
}

public sealed record OrderRejected(
    long Sequence, long Step, int AgentId, Side Side, OrderType Type, int Price, int Quantity, RejectReason Reason)
    : ExchangeEvent(Sequence, Step)
{
    public override string ToCsv() =>
        $"{Sequence},{Step},rejected,,{AgentId},{Side},{Type},{Price},{Quantity},,{Reason}";
}

/// <summary>
/// A trade. The taker's order arrived and crossed the maker's resting order; the trade
/// happens at the maker's price, and only the taker pays a fee.
/// </summary>
public sealed record Fill(
    long Sequence, long Step, long TakerOrderId, long MakerOrderId, int TakerAgentId, int MakerAgentId,
    Side TakerSide, int Price, int Quantity, decimal TakerFee)
    : ExchangeEvent(Sequence, Step)
{
    public override string ToCsv() =>
        $"{Sequence},{Step},fill,{TakerOrderId}:{MakerOrderId},{TakerAgentId}:{MakerAgentId},{TakerSide},,{Price},{Quantity},{Format(TakerFee)},";
}

public sealed record Cancelled(long Sequence, long Step, long OrderId, int AgentId, int Quantity, CancelReason Reason)
    : ExchangeEvent(Sequence, Step)
{
    public override string ToCsv() =>
        $"{Sequence},{Step},cancelled,{OrderId},{AgentId},,,,{Quantity},,{Reason}";
}

public sealed record MarketResolved(long Sequence, long Step, bool Outcome) : ExchangeEvent(Sequence, Step)
{
    public override string ToCsv() =>
        $"{Sequence},{Step},resolved,,,,,{(Outcome ? Prices.Payout : 0)},,,";
}
