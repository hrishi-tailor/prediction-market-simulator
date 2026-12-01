using PredictionMarkets.Exchange;

namespace PredictionMarkets.Tests.Exchange;

/// <summary>Shared setup: an engine with a few well-funded accounts and an in-memory log.</summary>
internal static class EngineFixture
{
    public const decimal StartingCash = 1_000_000m;

    public static (MatchingEngine Engine, ListEventSink Log) Create(
        int accounts = 4, int tickSize = Prices.PerCent, bool fees = false)
    {
        var log = new ListEventSink();
        var engine = new MatchingEngine(new ExchangeRules(tickSize, fees), log);
        for (int id = 1; id <= accounts; id++)
        {
            engine.OpenAccount(id, StartingCash);
        }

        return (engine, log);
    }

    /// <summary>Converts cents to the engine's price unit (tenths of a cent).</summary>
    public static int Cents(int cents) => cents * Prices.PerCent;
}
