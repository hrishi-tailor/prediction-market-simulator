using System.Globalization;
using PredictionMarkets.Simulation;

// Command-line entry point. Usage:
//   dotnet run -c Release --project src/Simulation -- run experiments/baseline.json --out results/baseline
//       [--threads N] [--events N] [--markets N]
// Arguments are parsed by hand: there are only a few, and a CLI library would be one more
// thing to learn and explain.

if (args.Length < 2 || args[0] != "run")
{
    Console.Error.WriteLine("usage: run <config.json> --out <dir> [--threads N] [--events N] [--markets N]");
    return 1;
}

string configPath = args[1];
string? outputDirectory = null;
int? threads = null;
int eventMarkets = 0;
int? marketsOverride = null;

for (int i = 2; i < args.Length; i += 2)
{
    if (i + 1 >= args.Length)
    {
        Console.Error.WriteLine($"missing value for {args[i]}");
        return 1;
    }

    string value = args[i + 1];
    switch (args[i])
    {
        case "--out":
            outputDirectory = value;
            break;
        case "--threads":
            threads = int.Parse(value, CultureInfo.InvariantCulture);
            break;
        case "--events":
            eventMarkets = int.Parse(value, CultureInfo.InvariantCulture);
            break;
        case "--markets":
            marketsOverride = int.Parse(value, CultureInfo.InvariantCulture);
            break;
        default:
            Console.Error.WriteLine($"unknown option {args[i]}");
            return 1;
    }
}

if (outputDirectory is null)
{
    Console.Error.WriteLine("--out is required");
    return 1;
}

SimulationConfig config = SimulationConfig.Load(configPath);
if (marketsOverride is int markets)
{
    // A smaller run for quick checks; the output records the number actually used.
    config = config with { Markets = markets };
}

Console.WriteLine($"Running {config.Name}: {config.Markets:N0} markets × {config.Steps:N0} steps (seed {config.Seed})");
RunSummary summary = ExperimentRunner.Run(config, outputDirectory, threads, eventMarkets);
Console.WriteLine($"Done in {summary.ElapsedSeconds:N1}s: {summary.Volume:N0} contracts traded, event hash {summary.EventLogHash[..16]}…");
return 0;
