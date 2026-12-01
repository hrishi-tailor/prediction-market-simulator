using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PredictionMarkets.Exchange;

namespace PredictionMarkets.Simulation;

/// <summary>Runs every market in a configuration and writes the output files.</summary>
public static class ExperimentRunner
{
    public const string MarketsHeader =
        "config,market_id,seed,true_p,outcome,horizon,bid,ask,price,spread,volume_to_horizon,volume_total";

    /// <param name="threads">Most markets to run at once (null = one per CPU core).</param>
    /// <param name="eventMarkets">Write the full event log for the first this-many markets.</param>
    public static RunSummary Run(SimulationConfig config, string outputDirectory, int? threads = null, int eventMarkets = 0)
    {
        Directory.CreateDirectory(outputDirectory);
        var stopwatch = Stopwatch.StartNew();
        var results = new MarketResult[config.Markets];
        var eventLogs = new string[Math.Min(eventMarkets, config.Markets)];

        // Markets are independent, so they can run on all cores at once. Each writes only its
        // own slot in the results array, and output is written afterwards in market order,
        // so the files are identical whatever the number of threads.
        var options = new ParallelOptions { MaxDegreeOfParallelism = threads ?? Environment.ProcessorCount };
        Parallel.For(0, config.Markets, options, marketId =>
        {
            if (marketId < eventLogs.Length)
            {
                using var writer = new StringWriter(CultureInfo.InvariantCulture);
                results[marketId] = MarketRunner.Run(config, marketId, new MarketCsvEventSink(writer, marketId));
                eventLogs[marketId] = writer.ToString();
            }
            else
            {
                results[marketId] = MarketRunner.Run(config, marketId);
            }
        });

        WriteMarkets(config, results, Path.Combine(outputDirectory, "markets.csv"));
        if (eventLogs.Length > 0)
        {
            File.WriteAllText(
                Path.Combine(outputDirectory, "events.csv"),
                "market_id," + CsvEventSink.Header + "\n" + string.Concat(eventLogs));
        }

        var summary = new RunSummary(
            Config: config,
            GitCommit: GitCommit(),
            DotnetVersion: Environment.Version.ToString(),
            ElapsedSeconds: Math.Round(stopwatch.Elapsed.TotalSeconds, 1),
            EventLogHash: CombinedHash(results),
            Events: results.Sum(r => r.EventCount),
            Volume: results.Sum(r => r.Volume),
            Rejections: results
                .SelectMany(r => r.Rejections)
                .GroupBy(kv => kv.Key.ToString())
                .ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value)));
        File.WriteAllText(
            Path.Combine(outputDirectory, "run.json"),
            JsonSerializer.Serialize(summary, SimulationConfig.JsonOptions));
        return summary;
    }

    private static void WriteMarkets(SimulationConfig config, MarketResult[] results, string path)
    {
        using var writer = new StreamWriter(path);
        writer.WriteLine(MarketsHeader);
        foreach (MarketResult market in results)
        {
            foreach (HorizonObservation obs in market.Observations)
            {
                // Prices go out in dollars (0–1), the unit the calibration study uses.
                string bid = obs.Bid is int b ? Dollars(b) : "";
                string ask = obs.Ask is int a ? Dollars(a) : "";
                string price = obs.Bid is int b2 && obs.Ask is int a2 ? Dollars((b2 + a2) / 2.0) : "";
                string spread = obs.Bid is int b3 && obs.Ask is int a3 ? Dollars(a3 - b3) : "";
                writer.WriteLine(string.Join(',',
                    config.Name,
                    market.MarketId.ToString(CultureInfo.InvariantCulture),
                    market.Seed.ToString(CultureInfo.InvariantCulture),
                    market.TrueProbability.ToString("R", CultureInfo.InvariantCulture),
                    market.Outcome ? "1" : "0",
                    obs.Horizon,
                    bid,
                    ask,
                    price,
                    spread,
                    obs.VolumeSoFar.ToString(CultureInfo.InvariantCulture),
                    market.Volume.ToString(CultureInfo.InvariantCulture)));
            }
        }
    }

    private static string Dollars(double tenthsOfCent) =>
        (tenthsOfCent / Prices.Payout).ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>One SHA-256 over every market's event-log hash, in market order.</summary>
    private static string CombinedHash(MarketResult[] results)
    {
        string joined = string.Join('\n', results.Select(r => r.EventHash));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined))).ToLowerInvariant();
    }

    private static string GitCommit()
    {
        try
        {
            var start = new ProcessStartInfo("git", "rev-parse --short HEAD") { RedirectStandardOutput = true };
            using Process? git = Process.Start(start);
            string? output = git?.StandardOutput.ReadToEnd().Trim();
            git?.WaitForExit();
            return string.IsNullOrEmpty(output) ? "unknown" : output;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "unknown"; // git not installed
        }
    }

    /// <summary>Writes events as CSV lines with the market id in front.</summary>
    private sealed class MarketCsvEventSink : IEventSink
    {
        private readonly TextWriter _writer;
        private readonly string _prefix;

        public MarketCsvEventSink(TextWriter writer, int marketId)
        {
            _writer = writer;
            _prefix = marketId.ToString(CultureInfo.InvariantCulture) + ",";
        }

        public void Record(ExchangeEvent exchangeEvent)
        {
            _writer.Write(_prefix);
            _writer.WriteLine(exchangeEvent.ToCsv());
        }
    }
}

/// <summary>What gets written to run.json alongside the results.</summary>
public sealed record RunSummary(
    SimulationConfig Config,
    string GitCommit,
    string DotnetVersion,
    double ElapsedSeconds,
    string EventLogHash,
    long Events,
    long Volume,
    Dictionary<string, long> Rejections);
