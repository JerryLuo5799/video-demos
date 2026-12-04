using Microsoft.EntityFrameworkCore;
using OrderService.Infrastructure;

namespace OrderService.Api.Products;

public sealed record ProductDto(string Sku, string Name, decimal UnitPrice, int OnHand, int Reserved, int Available);

public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/products", async (OrderDbContext db) =>
        {
            var products = await db.Products.OrderBy(p => p.Sku).ToListAsync();
            return products.Select(p => new ProductDto(p.Sku, p.Name, p.UnitPrice, p.OnHand, p.Reserved, p.Available));
        });

        app.MapGet("/products/{sku}", async (string sku, OrderDbContext db) =>
            await db.Products.FindAsync(sku) is { } p
                ? Results.Ok(new ProductDto(p.Sku, p.Name, p.UnitPrice, p.OnHand, p.Reserved, p.Available))
                : Results.NotFound());

        return app;
    }
}
