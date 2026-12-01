using System.Text.Json;
using System.Text.Json.Serialization;

namespace PredictionMarkets.Simulation;

/// <summary>
/// One experiment configuration, read from a JSON file in <c>experiments/</c>. Every
/// parameter of a run lives here, so the committed JSON files are the record of what was
/// chosen before any results existed. Money and prices are given in cents for readability
/// and converted to the engine's tenths of a cent when agents are built.
///
/// <c>required</c> makes deserialisation fail if a field is missing, instead of silently
/// using zero. <c>init</c> lets a property be set while the object is created, never after.
/// </summary>
public sealed record SimulationConfig
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required int Seed { get; init; }
    public required int Markets { get; init; }
    public required int Steps { get; init; }

    /// <summary>Horizon name → steps before close at which the price is recorded.</summary>
    public required Dictionary<string, int> Horizons { get; init; }

    public required ProbabilityRange TrueProbability { get; init; }
    public required ExchangeSettings Exchange { get; init; }
    public required InformedSettings Informed { get; init; }
    public required NoiseSettings Noise { get; init; }
    public required MakerSettings Makers { get; init; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, // a typo in a field name is an error
    };

    public static SimulationConfig Load(string path)
    {
        string json = File.ReadAllText(path);
        SimulationConfig config = JsonSerializer.Deserialize<SimulationConfig>(json, JsonOptions)
            ?? throw new InvalidDataException($"{path} is empty.");
        config.Validate();
        return config;
    }

    public void Validate()
    {
        foreach ((string name, int stepsBeforeClose) in Horizons)
        {
            if (stepsBeforeClose <= 0 || stepsBeforeClose >= Steps)
            {
                throw new InvalidDataException($"Horizon {name} must be between 1 and {Steps - 1} steps before close.");
            }
        }

        if (TrueProbability.Min <= 0 || TrueProbability.Max >= 1 || TrueProbability.Min > TrueProbability.Max)
        {
            throw new InvalidDataException("True probability range must lie inside (0, 1).");
        }

        if (Noise.LongshotShare is < 0 or > 1)
        {
            throw new InvalidDataException("Longshot share must be between 0 and 1.");
        }
    }
}

public sealed record ProbabilityRange(double Min, double Max);

/// <param name="TickSizeCents">1 for Kalshi's whole-cent tick, 0.1 for the finer option.</param>
public sealed record ExchangeSettings(decimal TickSizeCents, bool FeesEnabled);

public sealed record InformedSettings(
    int Count, double SignalNoise, double ThresholdCents, int Size, int MaxPosition, double Activity, decimal CashCents);

public sealed record NoiseSettings(
    int Count, int MinSize, int MaxSize, double Activity, double LongshotShare, double LongshotLean, decimal CashCents);

public sealed record MakerSettings(
    int Count, double HalfSpreadCents, int Size, double SkewCentsPerContract, double WidenCentsPerContract,
    int InventoryLimit, double ReferenceWeight, double Activity, decimal CashCents);
