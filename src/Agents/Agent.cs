namespace PredictionMarkets.Agents;

/// <summary>
/// Base class for every trader. Subclasses decide what to do when they get a turn.
/// <c>abstract</c> means there's no plain "Agent": every real agent is one of the subclasses,
/// and each must implement <see cref="Act"/>.
/// </summary>
public abstract class Agent
{
    protected Agent(int id, double activity)
    {
        Id = id;
        Activity = activity;
    }

    public int Id { get; }

    /// <summary>Chance of getting a turn in any one step.</summary>
    public double Activity { get; }

    /// <summary>Short label written to output files ("informed", "noise", "maker").</summary>
    public abstract string Kind { get; }

    /// <summary>Takes one turn: look at the market and maybe trade.</summary>
    public abstract void Act(MarketAccess market, Random rng);
}
