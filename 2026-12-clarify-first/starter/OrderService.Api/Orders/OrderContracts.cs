using OrderService.Domain;

namespace OrderService.Api.Orders;

public sealed record PlaceOrderRequest(string CustomerId, IReadOnlyList<PlaceOrderLine> Lines);

public sealed record PlaceOrderLine(string Sku, int Quantity);

public sealed record PayOrderRequest(string PaymentReference, decimal Amount);

public sealed record ShipOrderRequest(string TrackingNumber);

public sealed record OrderDto(
    Guid Id,
    string CustomerId,
    OrderStatus Status,
    DateTimeOffset PlacedAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? ShippedAt,
    string? TrackingNumber,
    decimal Total,
    IReadOnlyList<OrderLineDto> Lines,
    IReadOnlyList<PaymentDto> Payments)
{
    public static OrderDto From(Order order) => new(
        order.Id,
        order.CustomerId,
        order.Status,
        order.PlacedAt,
        order.PaidAt,
        order.ShippedAt,
        order.TrackingNumber,
        order.Total,
        order.Lines.Select(l => new OrderLineDto(l.Sku, l.Quantity, l.UnitPrice, l.LineTotal)).ToList(),
        order.Payments.Select(p => new PaymentDto(p.Reference, p.Amount, p.PaidAt)).ToList());
}

public sealed record OrderLineDto(string Sku, int Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record PaymentDto(string Reference, decimal Amount, DateTimeOffset PaidAt);
