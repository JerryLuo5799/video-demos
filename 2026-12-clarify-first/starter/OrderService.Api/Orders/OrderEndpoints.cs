namespace OrderService.Api.Orders;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/orders");

        orders.MapPost("/", async (PlaceOrderRequest request, OrderHandlers handlers) =>
        {
            var (order, error) = await handlers.PlaceAsync(request);
            return order is null
                ? ApiErrors.Conflict(error!)
                : Results.Created($"/orders/{order.Id}", order);
        });

        orders.MapGet("/", async (string? customerId, OrderHandlers handlers) =>
            Results.Ok(await handlers.ListAsync(customerId)));

        orders.MapGet("/{id:guid}", async (Guid id, OrderHandlers handlers) =>
            await handlers.GetAsync(id) is { } order ? Results.Ok(order) : Results.NotFound());

        orders.MapPost("/{id:guid}/pay", async (Guid id, PayOrderRequest request, OrderHandlers handlers) =>
            ApiErrors.ToResult(await handlers.PayAsync(id, request)));

        orders.MapPost("/{id:guid}/ship", async (Guid id, ShipOrderRequest request, OrderHandlers handlers) =>
            ApiErrors.ToResult(await handlers.ShipAsync(id, request)));

        return app;
    }
}
