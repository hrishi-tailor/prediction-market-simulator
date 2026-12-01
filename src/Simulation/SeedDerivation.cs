namespace PredictionMarkets.Simulation;

/// <summary>
/// Turns one configuration seed into an independent seed for every market.
///
/// Seeding market i with "seed + i" would give neighbouring markets closely related seeds.
/// Instead, (seed, i) goes through SplitMix64, a standard 64-bit mixing function that spreads
/// nearby inputs far apart. The same (seed, i) always gives the same market seed, so each
/// market can be rerun on its own, on any thread, in any order.
/// </summary>
public static class SeedDerivation
{
    public static int ForMarket(int configSeed, int marketIndex)
    {
        ulong state = ((ulong)(uint)configSeed << 32) | (uint)marketIndex;
        ulong mixed = SplitMix64(state);
        return (int)(mixed & 0x7FFF_FFFF); // System.Random takes a non-negative int seed
    }

    /// <summary>SplitMix64 (Steele, Lea and Flood, 2014), as used to seed Java's SplittableRandom.</summary>
    public static ulong SplitMix64(ulong x)
    {
        x += 0x9E37_79B9_7F4A_7C15;
        x = (x ^ (x >> 30)) * 0xBF58_476D_1CE4_E5B9;
        x = (x ^ (x >> 27)) * 0x94D0_49BB_1331_11EB;
        return x ^ (x >> 31);
    }
}
