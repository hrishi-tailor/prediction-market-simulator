namespace PredictionMarkets.Agents;

/// <summary>Small maths helpers shared by agents and the simulation.</summary>
public static class Probability
{
    public static double Logit(double p) => Math.Log(p / (1 - p));

    public static double Sigmoid(double x) => 1 / (1 + Math.Exp(-x));

    /// <summary>
    /// A standard normal draw using the Box–Muller transform: two uniform numbers become one
    /// normally distributed number. <c>System.Random</c> has no normal sampler of its own.
    /// </summary>
    public static double StandardNormal(Random rng)
    {
        double u1 = 1.0 - rng.NextDouble(); // in (0, 1], so the logarithm is finite
        double u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
