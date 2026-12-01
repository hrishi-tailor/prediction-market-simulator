namespace PredictionMarkets.Exchange;

/// <summary>
/// A limit order book for one market, with price-time priority.
///
/// Prices are bounded (1¢ to 99¢ in tenths of a cent), so each side is an array with one
/// slot per possible price. Each slot holds a FIFO queue of resting orders at that price:
/// the first order in the queue arrived first and fills first (time priority). Best bid and
/// best ask are remembered, so finding them is instant (price priority).
///
/// The queue is a <see cref="LinkedList{T}"/> because cancels remove orders from the middle.
/// A dictionary from order id to its linked-list node makes that removal O(1).
/// </summary>
public sealed class OrderBook
{
    private readonly LinkedList<Order>?[] _bids = new LinkedList<Order>?[Prices.Max + 1];
    private readonly LinkedList<Order>?[] _asks = new LinkedList<Order>?[Prices.Max + 1];
    private readonly int[] _bidQuantity = new int[Prices.Max + 1];
    private readonly int[] _askQuantity = new int[Prices.Max + 1];
    private readonly Dictionary<long, LinkedListNode<Order>> _byId = new();

    /// <summary>Highest resting buy price, or null if there are no bids.</summary>
    public int? BestBid { get; private set; }

    /// <summary>Lowest resting sell price, or null if there are no asks.</summary>
    public int? BestAsk { get; private set; }

    /// <summary>Number of resting orders on both sides.</summary>
    public int OrderCount => _byId.Count;

    /// <summary>Total resting quantity at one price on one side.</summary>
    public int QuantityAt(Side side, int price) =>
        side == Side.Buy ? _bidQuantity[price] : _askQuantity[price];

    /// <summary>Looks up a resting order by id.</summary>
    public Order? Find(long orderId) =>
        _byId.TryGetValue(orderId, out LinkedListNode<Order>? node) ? node.Value : null;

    /// <summary>The order that would fill first on one side (the oldest at the best price).</summary>
    public Order? PeekBest(Side side)
    {
        int? best = side == Side.Buy ? BestBid : BestAsk;
        if (best is null)
        {
            return null;
        }

        return Levels(side)[best.Value]!.First!.Value;
    }

    /// <summary>
    /// Price levels on one side, best first, as (price, total quantity) pairs.
    /// Lets agents and tests look at depth without touching the orders themselves.
    /// </summary>
    public IEnumerable<(int Price, int Quantity)> Depth(Side side)
    {
        int[] quantities = side == Side.Buy ? _bidQuantity : _askQuantity;
        if (side == Side.Buy)
        {
            for (int price = Prices.Max; price >= Prices.Min; price--)
            {
                if (quantities[price] > 0)
                {
                    yield return (price, quantities[price]);
                }
            }
        }
        else
        {
            for (int price = Prices.Min; price <= Prices.Max; price++)
            {
                if (quantities[price] > 0)
                {
                    yield return (price, quantities[price]);
                }
            }
        }
    }

    /// <summary>All resting orders, in no particular order. Used by checks and settlement.</summary>
    public IEnumerable<Order> AllOrders() => _byId.Values.Select(node => node.Value);

    /// <summary>Puts an order at the back of the queue at its price.</summary>
    internal void Add(Order order)
    {
        LinkedList<Order>?[] levels = Levels(order.Side);
        LinkedList<Order> queue = levels[order.Price] ??= new LinkedList<Order>();
        _byId.Add(order.Id, queue.AddLast(order));
        Quantities(order.Side)[order.Price] += order.Remaining;

        if (order.Side == Side.Buy && (BestBid is null || order.Price > BestBid))
        {
            BestBid = order.Price;
        }
        else if (order.Side == Side.Sell && (BestAsk is null || order.Price < BestAsk))
        {
            BestAsk = order.Price;
        }
    }

    /// <summary>Fills part or all of a resting order; removes it once nothing is left.</summary>
    internal void Fill(Order order, int quantity)
    {
        order.Remaining -= quantity;
        Quantities(order.Side)[order.Price] -= quantity;
        if (order.Remaining == 0)
        {
            Unlink(order);
        }
    }

    /// <summary>Takes a resting order off the book. Returns the order, or null if not found.</summary>
    internal Order? Remove(long orderId)
    {
        Order? order = Find(orderId);
        if (order is null)
        {
            return null;
        }

        Quantities(order.Side)[order.Price] -= order.Remaining;
        Unlink(order);
        return order;
    }

    private void Unlink(Order order)
    {
        LinkedListNode<Order> node = _byId[order.Id];
        _byId.Remove(order.Id);
        LinkedList<Order> queue = node.List!;
        queue.Remove(node);
        if (queue.Count > 0)
        {
            return;
        }

        // The level is now empty. If it was the best price, walk outward to the next one.
        if (order.Side == Side.Buy && order.Price == BestBid)
        {
            BestBid = NextOccupied(_bids, order.Price, step: -1);
        }
        else if (order.Side == Side.Sell && order.Price == BestAsk)
        {
            BestAsk = NextOccupied(_asks, order.Price, step: +1);
        }
    }

    private static int? NextOccupied(LinkedList<Order>?[] levels, int from, int step)
    {
        for (int price = from + step; price >= Prices.Min && price <= Prices.Max; price += step)
        {
            if (levels[price] is { Count: > 0 })
            {
                return price;
            }
        }

        return null;
    }

    private LinkedList<Order>?[] Levels(Side side) => side == Side.Buy ? _bids : _asks;

    private int[] Quantities(Side side) => side == Side.Buy ? _bidQuantity : _askQuantity;
}
