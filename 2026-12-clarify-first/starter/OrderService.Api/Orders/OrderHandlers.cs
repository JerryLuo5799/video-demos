using Microsoft.EntityFrameworkCore;
using OrderService.Domain;
using OrderService.Infrastructure;

namespace OrderService.Api.Orders;

/// <summary>
/// Application logic for orders: loads aggregates, calls domain commands, keeps stock in step, saves.
/// The current time always comes from the injected <see cref="TimeProvider"/> (docs/adr/0001).
/// </summary>
public sealed class OrderHandlers(OrderDbContext db, TimeProvider clock)
{
    public async Task<(OrderDto? Order, DomainError? Error)> PlaceAsync(PlaceOrderRequest request)
    {
        var skus = request.Lines.Select(l => l.Sku).Distinct().ToList();
        var products = await db.Products.Where(p => skus.Contains(p.Sku)).ToDictionaryAsync(p => p.Sku);

        var lines = new List<OrderLine>();
        foreach (var requested in request.Lines)
        {
            if (!products.TryGetValue(requested.Sku, out var product))
            {
                return (null, StockErrors.UnknownProduct(requested.Sku));
            }

            lines.Add(new OrderLine(product.Sku, requested.Quantity, product.UnitPrice));
        }

        var (order, error) = Order.Place(request.CustomerId, lines, clock.GetUtcNow());
        if (order is null)
        {
            return (null, error);
        }

        // Reserve every line; if one line cannot be reserved, release what was already reserved.
        var reserved = new List<OrderLine>();
        foreach (var line in order.Lines)
        {
            var result = products[line.Sku].Reserve(line.Quantity);
            if (!result.IsSuccess)
            {
                foreach (var done in reserved)
                {
                    products[done.Sku].Release(done.Quantity);
                }

                return (null, result.Error);
            }

            reserved.Add(line);
        }

        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return (OrderDto.From(order), null);
    }

    public async Task<OrderDto?> GetAsync(Guid id)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id);
        return order is null ? null : OrderDto.From(order);
    }

    public async Task<IReadOnlyList<OrderDto>> ListAsync(string? customerId)
    {
        var query = db.Orders.AsQueryable();
        if (!string.IsNullOrWhiteSpace(customerId))
        {
            query = query.Where(o => o.CustomerId == customerId);
        }

        var orders = await query.ToListAsync();
        return orders.OrderBy(o => o.PlacedAt).Select(OrderDto.From).ToList();
    }

    public async Task<(OrderDto? Order, DomainError? Error)> PayAsync(Guid id, PayOrderRequest request)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id);
        if (order is null)
        {
            return (null, null);
        }

        var result = order.Pay(request.PaymentReference, request.Amount, clock.GetUtcNow());
        if (!result.IsSuccess)
        {
            return (null, result.Error);
        }

        await db.SaveChangesAsync();
        return (OrderDto.From(order), null);
    }

    public async Task<(OrderDto? Order, DomainError? Error)> ShipAsync(Guid id, ShipOrderRequest request)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id);
        if (order is null)
        {
            return (null, null);
        }

        var wasShipped = order.Status == OrderStatus.Shipped;
        var result = order.Ship(request.TrackingNumber, clock.GetUtcNow());
        if (!result.IsSuccess)
        {
            return (null, result.Error);
        }

        // Commit the reservation only the first time; shipping again is a no-op (docs/adr/0002).
        if (!wasShipped)
        {
            var skus = order.Lines.Select(l => l.Sku).ToList();
            var products = await db.Products.Where(p => skus.Contains(p.Sku)).ToDictionaryAsync(p => p.Sku);
            foreach (var line in order.Lines)
            {
                products[line.Sku].CommitReservation(line.Quantity);
            }
        }

        await db.SaveChangesAsync();
        return (OrderDto.From(order), null);
    }
}
