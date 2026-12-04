namespace OrderService.Domain;

/// <summary>
/// Order lifecycle: Placed → Paid → Shipped. Status only moves forward (see docs/adr/0002).
/// Every command is idempotent: repeating a command that already took effect succeeds without changing anything.
/// </summary>
public sealed class Order
{
    private readonly List<OrderLine> _lines = [];
    private readonly List<Payment> _payments = [];

    private Order()
    {
        CustomerId = "";
    }

    public Guid Id { get; private set; }

    public string CustomerId { get; private set; }

    public OrderStatus Status { get; private set; }

    public DateTimeOffset PlacedAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public DateTimeOffset? ShippedAt { get; private set; }

    public string? TrackingNumber { get; private set; }

    public IReadOnlyList<OrderLine> Lines => _lines;

    public IReadOnlyList<Payment> Payments => _payments;

    public decimal Total => _lines.Sum(l => l.LineTotal);

    public static (Order? Order, DomainError? Error) Place(
        string customerId,
        IReadOnlyList<OrderLine> lines,
        DateTimeOffset now)
    {
        if (lines.Count == 0)
        {
            return (null, OrderErrors.EmptyOrder);
        }

        if (lines.Any(l => l.Quantity <= 0))
        {
            return (null, OrderErrors.InvalidQuantity);
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            Status = OrderStatus.Placed,
            PlacedAt = now,
        };
        order._lines.AddRange(lines);
        return (order, null);
    }

    /// <summary>Records a payment. Paying again with the same reference is a no-op.</summary>
    public DomainResult Pay(string paymentReference, decimal amount, DateTimeOffset now)
    {
        if (_payments.Any(p => p.Reference == paymentReference))
        {
            return DomainResult.Ok();
        }

        if (Status != OrderStatus.Placed)
        {
            return DomainResult.Fail(OrderErrors.NotPayable);
        }

        if (amount != Total)
        {
            return DomainResult.Fail(OrderErrors.AmountMismatch);
        }

        _payments.Add(new Payment(paymentReference, amount, now));
        Status = OrderStatus.Paid;
        PaidAt = now;
        return DomainResult.Ok();
    }

    /// <summary>Marks the order as shipped. Shipping again with the same tracking number is a no-op.</summary>
    public DomainResult Ship(string trackingNumber, DateTimeOffset now)
    {
        if (Status == OrderStatus.Shipped)
        {
            return TrackingNumber == trackingNumber
                ? DomainResult.Ok()
                : DomainResult.Fail(OrderErrors.AlreadyShipped);
        }

        if (Status != OrderStatus.Paid)
        {
            return DomainResult.Fail(OrderErrors.NotShippable);
        }

        Status = OrderStatus.Shipped;
        ShippedAt = now;
        TrackingNumber = trackingNumber;
        return DomainResult.Ok();
    }
}

public enum OrderStatus
{
    Placed,
    Paid,
    Shipped,
}

public sealed record OrderLine(string Sku, int Quantity, decimal UnitPrice)
{
    public decimal LineTotal => Quantity * UnitPrice;
}

public sealed record Payment(string Reference, decimal Amount, DateTimeOffset PaidAt);
