namespace PredictionMarkets.Exchange;

/// <summary>
/// The exchange for one binary market: accounts, the order book, matching, fees, settlement
/// and the event log.
///
/// Matching follows price-time priority. An incoming order trades against the best opposite
/// price first and, within a price, against the oldest order first. Each trade happens at
/// the resting (maker) order's price. Whatever is left of a limit order then rests on the
/// book; whatever is left of a market order is cancelled.
/// </summary>
public sealed class MatchingEngine
{
    // The largest fee one contract can pay (at 50¢). The risk check reserves this much per
    // contract, so a trader can always afford the fees on orders it has already placed.
    private static readonly decimal MaxFeePerContract = KalshiFee.PerContractCents(Prices.Payout / 2);

    private readonly Dictionary<int, Account> _accounts = new();
    private readonly IEventSink _events;
    private long _nextOrderId = 1;
    private long _nextSequence = 1;

    public MatchingEngine(ExchangeRules rules, IEventSink events)
    {
        Rules = rules;
        _events = events;
    }

    public ExchangeRules Rules { get; }

    public OrderBook Book { get; } = new();

    /// <summary>Fees collected so far, in cents. Counted in the cash conservation check.</summary>
    public decimal FeesCollected { get; private set; }

    /// <summary>Price of the most recent trade, or null before the first one.</summary>
    public int? LastTradePrice { get; private set; }

    /// <summary>Contracts traded so far.</summary>
    public long Volume { get; private set; }

    /// <summary>The simulation clock. Copied into every event.</summary>
    public long Step { get; set; }

    /// <summary>Set once the market has resolved. No orders are accepted after that.</summary>
    public bool? Outcome { get; private set; }

    public IReadOnlyCollection<Account> Accounts => _accounts.Values;

    public Account OpenAccount(int agentId, decimal cash)
    {
        var account = new Account(agentId, cash);
        _accounts.Add(agentId, account);
        return account;
    }

    public Account GetAccount(int agentId) => _accounts[agentId];

    public SubmitResult SubmitLimit(int agentId, Side side, int price, int quantity) =>
        Submit(agentId, side, OrderType.Limit, price, quantity);

    /// <summary>
    /// A market order takes whatever the book offers. For the risk check it is priced at the
    /// worst possible price (99¢ to buy, 1¢ to sell).
    /// </summary>
    public SubmitResult SubmitMarket(int agentId, Side side, int quantity) =>
        Submit(agentId, side, OrderType.Market, side == Side.Buy ? Prices.Max : Prices.Min, quantity);

    /// <summary>Cancels a resting order. Returns false if it isn't resting or isn't the agent's.</summary>
    public bool Cancel(int agentId, long orderId)
    {
        Order? order = Book.Find(orderId);
        if (order is null || order.AgentId != agentId)
        {
            return false;
        }

        CancelResting(order, CancelReason.Requested);
        return true;
    }

    /// <summary>
    /// Closes the market: cancels every resting order, then pays 100¢ per Yes contract held
    /// if the outcome is Yes. Short positions pay that amount instead.
    /// </summary>
    public void Resolve(bool outcome)
    {
        if (Outcome is not null)
        {
            throw new InvalidOperationException("The market has already resolved.");
        }

        foreach (Order order in Book.AllOrders().OrderBy(o => o.Id).ToList())
        {
            CancelResting(order, CancelReason.MarketClosed);
        }

        foreach (Account account in _accounts.Values)
        {
            if (outcome)
            {
                account.Cash += Prices.ToCents((long)account.Position * Prices.Payout);
            }

            account.Position = 0;
        }

        Outcome = outcome;
        _events.Record(new MarketResolved(_nextSequence++, Step, outcome));
    }

    private SubmitResult Submit(int agentId, Side side, OrderType type, int price, int quantity)
    {
        RejectReason? problem = Validate(agentId, side, type, price, quantity);
        if (problem is not null)
        {
            _events.Record(new OrderRejected(_nextSequence++, Step, agentId, side, type, price, quantity, problem.Value));
            return SubmitResult.Rejected(problem.Value);
        }

        var order = new Order(_nextOrderId++, agentId, side, price, quantity);
        _events.Record(new OrderAccepted(_nextSequence++, Step, order.Id, agentId, side, type, price, quantity));

        int filled = Match(order);

        if (order.Remaining == 0)
        {
            return new SubmitResult(order.Id, null, filled, 0);
        }

        if (type == OrderType.Market)
        {
            _events.Record(new Cancelled(_nextSequence++, Step, order.Id, agentId, order.Remaining, CancelReason.MarketOrderUnfilled));
            return new SubmitResult(order.Id, null, filled, 0);
        }

        Book.Add(order);
        AddOpenExposure(_accounts[agentId], order.Side, order.Price, order.Remaining);
        return new SubmitResult(order.Id, null, filled, order.Remaining);
    }

    private RejectReason? Validate(int agentId, Side side, OrderType type, int price, int quantity)
    {
        if (Outcome is not null || !_accounts.TryGetValue(agentId, out Account? account))
        {
            return RejectReason.UnknownAgent;
        }

        if (quantity <= 0)
        {
            return RejectReason.InvalidQuantity;
        }

        if (price < Prices.Min || price > Prices.Max)
        {
            return RejectReason.PriceOutOfRange;
        }

        // Market orders carry a placeholder worst-case price, so the tick doesn't apply.
        if (type == OrderType.Limit && !Rules.IsValidPrice(price))
        {
            return RejectReason.PriceOffTick;
        }

        if (!CanAfford(account, side, price, quantity))
        {
            return RejectReason.InsufficientFunds;
        }

        return null;
    }

    /// <summary>
    /// The risk check. Imagine the worst case for each outcome, with every resting order and
    /// the new one filled at its limit price:
    ///   if Yes, every sell fills and loses (100¢ − price) per contract;
    ///   if No, every buy fills and loses its price per contract.
    /// The trader must still have non-negative cash in both cases, after reserving the
    /// largest possible fee on every contract. This keeps every balance non-negative.
    /// </summary>
    private bool CanAfford(Account account, Side side, int price, int quantity)
    {
        int buyQuantity = account.OpenBuyQuantity + (side == Side.Buy ? quantity : 0);
        long buyNotional = account.OpenBuyNotional + (side == Side.Buy ? (long)quantity * price : 0);
        int sellQuantity = account.OpenSellQuantity + (side == Side.Sell ? quantity : 0);
        long sellNotional = account.OpenSellNotional + (side == Side.Sell ? (long)quantity * price : 0);

        decimal feeReserve = Rules.FeesEnabled ? MaxFeePerContract * (buyQuantity + sellQuantity) : 0m;

        decimal worstIfYes = account.Cash
            + Prices.ToCents((long)account.Position * Prices.Payout)
            + Prices.ToCents(sellNotional - (long)sellQuantity * Prices.Payout)
            - feeReserve;
        decimal worstIfNo = account.Cash - Prices.ToCents(buyNotional) - feeReserve;

        return worstIfYes >= 0 && worstIfNo >= 0;
    }

    /// <summary>Trades the incoming order against the opposite side. Returns contracts filled.</summary>
    private int Match(Order taker)
    {
        Side makerSide = taker.Side == Side.Buy ? Side.Sell : Side.Buy;
        int filled = 0;

        while (taker.Remaining > 0)
        {
            Order? maker = Book.PeekBest(makerSide);
            if (maker is null || !Crosses(taker, maker.Price))
            {
                break;
            }

            if (maker.AgentId == taker.AgentId)
            {
                // Self-trade prevention: a trader never trades with itself. Its old order goes.
                CancelResting(maker, CancelReason.SelfTrade);
                continue;
            }

            int quantity = Math.Min(taker.Remaining, maker.Remaining);
            Trade(taker, maker, quantity);
            filled += quantity;
        }

        return filled;
    }

    private static bool Crosses(Order taker, int makerPrice) =>
        taker.Side == Side.Buy ? makerPrice <= taker.Price : makerPrice >= taker.Price;

    private void Trade(Order taker, Order maker, int quantity)
    {
        int price = maker.Price;
        decimal cost = Prices.ToCents((long)price * quantity);
        decimal fee = Rules.TakerFeeCents(price, quantity);
        Account takerAccount = _accounts[taker.AgentId];
        Account makerAccount = _accounts[maker.AgentId];

        // Buyer pays the seller; the taker also pays the fee to the exchange.
        int direction = taker.Side == Side.Buy ? 1 : -1;
        takerAccount.Cash -= direction * cost + fee;
        takerAccount.Position += direction * quantity;
        makerAccount.Cash += direction * cost;
        makerAccount.Position -= direction * quantity;
        FeesCollected += fee;
        LastTradePrice = price;
        Volume += quantity;

        taker.Remaining -= quantity;
        RemoveOpenExposure(makerAccount, maker.Side, maker.Price, quantity);
        Book.Fill(maker, quantity);

        _events.Record(new Fill(
            _nextSequence++, Step, taker.Id, maker.Id, taker.AgentId, maker.AgentId, taker.Side, price, quantity, fee));
    }

    private void CancelResting(Order order, CancelReason reason)
    {
        int quantity = order.Remaining;
        Book.Remove(order.Id);
        RemoveOpenExposure(_accounts[order.AgentId], order.Side, order.Price, quantity);
        _events.Record(new Cancelled(_nextSequence++, Step, order.Id, order.AgentId, quantity, reason));
    }

    private static void AddOpenExposure(Account account, Side side, int price, int quantity)
    {
        if (side == Side.Buy)
        {
            account.OpenBuyQuantity += quantity;
            account.OpenBuyNotional += (long)quantity * price;
        }
        else
        {
            account.OpenSellQuantity += quantity;
            account.OpenSellNotional += (long)quantity * price;
        }
    }

    private static void RemoveOpenExposure(Account account, Side side, int price, int quantity) =>
        AddOpenExposure(account, side, price, -quantity);
}
