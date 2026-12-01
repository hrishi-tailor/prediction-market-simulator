using System.Security.Cryptography;
using System.Text;

namespace PredictionMarkets.Exchange;

/// <summary>
/// Somewhere to send exchange events. The engine only knows this interface, so the same
/// engine can keep events in memory (tests), write them to a file, hash them (determinism
/// checks), or ignore them (benchmarks).
/// </summary>
public interface IEventSink
{
    void Record(ExchangeEvent exchangeEvent);
}

/// <summary>Discards events.</summary>
public sealed class NullEventSink : IEventSink
{
    public static readonly NullEventSink Instance = new();

    public void Record(ExchangeEvent exchangeEvent)
    {
    }
}

/// <summary>Keeps every event in a list.</summary>
public sealed class ListEventSink : IEventSink
{
    public List<ExchangeEvent> Events { get; } = new();

    public void Record(ExchangeEvent exchangeEvent) => Events.Add(exchangeEvent);
}

/// <summary>Writes each event as one CSV line.</summary>
public sealed class CsvEventSink : IEventSink
{
    public const string Header = "sequence,step,kind,order_ids,agent_ids,side,type,price,quantity,taker_fee,reason";

    private readonly TextWriter _writer;

    public CsvEventSink(TextWriter writer)
    {
        _writer = writer;
    }

    public void Record(ExchangeEvent exchangeEvent) => _writer.WriteLine(exchangeEvent.ToCsv());
}

/// <summary>
/// Feeds every event's CSV line into SHA-256. Two runs produced identical event logs exactly
/// when their hashes match, without storing the logs.
/// </summary>
public sealed class HashingEventSink : IEventSink
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public long Count { get; private set; }

    public void Record(ExchangeEvent exchangeEvent)
    {
        _hash.AppendData(Encoding.UTF8.GetBytes(exchangeEvent.ToCsv() + "\n"));
        Count++;
    }

    /// <summary>The hash so far, as lowercase hex.</summary>
    public string HexDigest() => Convert.ToHexString(_hash.GetCurrentHash()).ToLowerInvariant();
}

/// <summary>Sends each event to several sinks.</summary>
public sealed class FanOutEventSink : IEventSink
{
    private readonly IEventSink[] _sinks;

    public FanOutEventSink(params IEventSink[] sinks)
    {
        _sinks = sinks;
    }

    public void Record(ExchangeEvent exchangeEvent)
    {
        foreach (IEventSink sink in _sinks)
        {
            sink.Record(exchangeEvent);
        }
    }
}
