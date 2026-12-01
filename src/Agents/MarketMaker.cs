using PredictionMarkets.Exchange;

namespace PredictionMarkets.Agents;

/// <summary>
/// Quotes a bid and an ask, earning the spread from traders who cross it. It knows nothing
/// about the true probability; it only learns from trades.
///
/// On each turn it:
/// 1. moves its reference price part of the way toward the last trade price (an exponential
///    moving average), starting from 50¢;
/// 2. skews the centre of its quotes against its inventory (long → quote lower, to sell);
/// 3. widens its half-spread as its inventory grows, because it is carrying more risk;
/// 4. stops quoting the side that would push its inventory past its limit;
/// 5. cancels its old quotes and posts new ones.
/// </summary>
public sealed class MarketMaker : Agent
{
    private readonly MarketMakerSettings _settings;
    private double _reference = Prices.Payout / 2;

    public MarketMaker(int id, double activity, MarketMakerSettings settings)
        : base(id, activity)
    {
        _settings = settings;
    }

    public override string Kind => "maker";

    public override void Act(MarketAccess market, Random rng)
    {
        if (market.LastTradePrice is int last)
        {
            _reference += _settings.ReferenceWeight * (last - _reference);
        }

        int inventory = market.Position;
        double centre = _reference - _settings.Skew * inventory;
        double halfSpread = _settings.HalfSpread + _settings.Widen * Math.Abs(inventory);
        int bid = market.FloorToTick(centre - halfSpread);
        int ask = market.CeilingToTick(centre + halfSpread);
        if (bid >= ask)
        {
            // Only possible when both were clamped to the same edge of the price range.
            if (ask < Prices.Max)
            {
                ask = bid + market.Rules.TickSize;
            }
            else
            {
                bid = ask - market.Rules.TickSize;
            }
        }

        market.CancelAll();
        if (inventory < _settings.InventoryLimit)
        {
            market.BuyLimit(bid, Math.Min(_settings.Size, _settings.InventoryLimit - inventory));
        }

        if (inventory > -_settings.InventoryLimit)
        {
            market.SellLimit(ask, Math.Min(_settings.Size, _settings.InventoryLimit + inventory));
        }
    }
}

/// <summary>Market maker settings. Prices and spreads are in tenths of a cent.</summary>
/// <param name="HalfSpread">Distance from the centre to each quote when inventory is zero.</param>
/// <param name="Size">Contracts quoted on each side.</param>
/// <param name="Skew">How far the centre moves per contract of inventory.</param>
/// <param name="Widen">How much the half-spread grows per contract of inventory.</param>
/// <param name="InventoryLimit">Largest position, long or short, the maker will take on.</param>
/// <param name="ReferenceWeight">Weight on the last trade price when updating the reference (0–1).</param>
public sealed record MarketMakerSettings(
    double HalfSpread, int Size, double Skew, double Widen, int InventoryLimit, double ReferenceWeight);
