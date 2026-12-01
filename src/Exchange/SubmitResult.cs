namespace PredictionMarkets.Exchange;

/// <summary>What happened to a submitted order.</summary>
/// <param name="OrderId">Id given to the order, or null if it was rejected.</param>
/// <param name="Rejection">Why it was rejected, or null if it was accepted.</param>
/// <param name="FilledQuantity">Contracts that traded straight away.</param>
/// <param name="RestingQuantity">Contracts left resting on the book (always 0 for market orders).</param>
public sealed record SubmitResult(long? OrderId, RejectReason? Rejection, int FilledQuantity, int RestingQuantity)
{
    public bool Accepted => Rejection is null;

    public static SubmitResult Rejected(RejectReason reason) => new(null, reason, 0, 0);
}
