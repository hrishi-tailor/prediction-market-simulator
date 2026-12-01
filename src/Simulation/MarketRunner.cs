using PredictionMarkets.Agents;
using PredictionMarkets.Exchange;

namespace PredictionMarkets.Simulation;

/// <summary>The price observed in one market at one horizon before close.</summary>
public sealed record HorizonObservation(string Horizon, int? Bid, int? Ask, long VolumeSoFar);

/// <summary>Everything recorded about one simulated market.</summary>
public sealed record MarketResult(
    int MarketId,
    int Seed,
    double TrueProbability,
    bool Outcome,
    long Volume,
    IReadOnlyList<HorizonObservation> Observations,
    string EventHash,
    long EventCount,
    IReadOnlyDictionary<RejectReason, long> Rejections);

/// <summary>
/// Runs one market from open to close. Everything a market needs (its random number
/// generator, exchange and agents) is created here and thrown away afterwards, so markets
/// share no state and can run in parallel without affecting each other's results.
/// </summary>
public static class MarketRunner
{
    public static MarketResult Run(SimulationConfig config, int marketId, IEventSink? extraSink = null)
    {
        int seed = SeedDerivation.ForMarket(config.Seed, marketId);
        var rng = new Random(seed);

        // Nature moves first: the true probability and the outcome. No agent sees either directly.
        double p = config.TrueProbability.Min + (config.TrueProbability.Max - config.TrueProbability.Min) * rng.NextDouble();
        bool outcome = rng.NextDouble() < p;

        var hash = new HashingEventSink();
        var stats = new RejectionCounter();
        IEventSink sink = extraSink is null ? new FanOutEventSink(hash, stats) : new FanOutEventSink(hash, stats, extraSink);
        var engine = new MatchingEngine(
            new ExchangeRules(ToTenths(config.Exchange.TickSizeCents), config.Exchange.FeesEnabled), sink);

        List<Agent> agents = CreateAgents(config, p, rng, engine);
        Dictionary<int, MarketAccess> access = agents.ToDictionary(a => a.Id, a => new MarketAccess(engine, a.Id));
        decimal startingCash = engine.Accounts.Sum(a => a.Cash);

        // Steps-before-close → horizon name, for the steps where prices are recorded.
        Dictionary<int, string> recordAtStep = config.Horizons.ToDictionary(h => config.Steps - h.Value, h => h.Key);
        var observations = new List<HorizonObservation>();
        var active = new List<Agent>();

        for (int step = 1; step <= config.Steps; step++)
        {
            engine.Step = step;

            // Each agent gets a turn with its own probability; turns happen in a random order,
            // so no agent always goes first.
            active.Clear();
            foreach (Agent agent in agents)
            {
                if (rng.NextDouble() < agent.Activity)
                {
                    active.Add(agent);
                }
            }

            Agent[] turnOrder = active.ToArray();
            rng.Shuffle(turnOrder);
            foreach (Agent agent in turnOrder)
            {
                agent.Act(access[agent.Id], rng);
            }

            if (recordAtStep.TryGetValue(step, out string? horizon))
            {
                observations.Add(new HorizonObservation(horizon, engine.Book.BestBid, engine.Book.BestAsk, engine.Volume));
            }
        }

        if (engine.Accounts.Sum(a => a.Position) != 0)
        {
            throw new InvalidOperationException($"Market {marketId}: contracts held do not net to zero.");
        }

        engine.Step = config.Steps + 1;
        engine.Resolve(outcome);

        // Conservation: settlement and fees only move cash around, never create or destroy it.
        decimal endingCash = engine.Accounts.Sum(a => a.Cash) + engine.FeesCollected;
        if (endingCash != startingCash)
        {
            throw new InvalidOperationException($"Market {marketId}: cash not conserved ({startingCash} → {endingCash}).");
        }

        return new MarketResult(
            marketId, seed, p, outcome, engine.Volume, observations, hash.HexDigest(), hash.Count, stats.Counts);
    }

    /// <summary>
    /// Builds the traders and opens their accounts. Agent ids: informed traders first, then
    /// noise traders (longshot-preferring ones first), then market makers.
    /// </summary>
    public static List<Agent> CreateAgents(SimulationConfig config, double trueProbability, Random rng, MatchingEngine engine)
    {
        var agents = new List<Agent>();
        int nextId = 1;

        InformedSettings informed = config.Informed;
        for (int i = 0; i < informed.Count; i++)
        {
            double estimate = InformedTrader.DrawEstimate(trueProbability, informed.SignalNoise, rng);
            agents.Add(new InformedTrader(nextId, informed.Activity, estimate, ToTenths(informed.ThresholdCents), informed.Size, informed.MaxPosition));
            engine.OpenAccount(nextId++, informed.CashCents);
        }

        NoiseSettings noise = config.Noise;
        int longshotCount = (int)Math.Round(noise.LongshotShare * noise.Count, MidpointRounding.AwayFromZero);
        for (int i = 0; i < noise.Count; i++)
        {
            agents.Add(new NoiseTrader(nextId, noise.Activity, noise.MinSize, noise.MaxSize, i < longshotCount, noise.LongshotLean));
            engine.OpenAccount(nextId++, noise.CashCents);
        }

        MakerSettings makers = config.Makers;
        var settings = new MarketMakerSettings(
            HalfSpread: makers.HalfSpreadCents * Prices.PerCent,
            Size: makers.Size,
            Skew: makers.SkewCentsPerContract * Prices.PerCent,
            Widen: makers.WidenCentsPerContract * Prices.PerCent,
            InventoryLimit: makers.InventoryLimit,
            ReferenceWeight: makers.ReferenceWeight);
        for (int i = 0; i < makers.Count; i++)
        {
            agents.Add(new MarketMaker(nextId, makers.Activity, settings));
            engine.OpenAccount(nextId++, makers.CashCents);
        }

        return agents;
    }

    private static int ToTenths(double cents) => (int)Math.Round(cents * Prices.PerCent);

    private static int ToTenths(decimal cents) => (int)Math.Round(cents * Prices.PerCent);

    /// <summary>Counts rejected orders by reason, to report how often the risk check binds.</summary>
    private sealed class RejectionCounter : IEventSink
    {
        public Dictionary<RejectReason, long> Counts { get; } = new();

        public void Record(ExchangeEvent exchangeEvent)
        {
            if (exchangeEvent is OrderRejected rejected)
            {
                Counts[rejected.Reason] = Counts.GetValueOrDefault(rejected.Reason) + 1;
            }
        }
    }
}
