using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderService.Domain;

namespace OrderService.Infrastructure;

public static class InfrastructureSetup
{
    /// <summary>
    /// Registers an in-memory SQLite database. The connection is a singleton and stays open, so the
    /// database lives exactly as long as the host: every app (and every test host) starts empty.
    /// </summary>
    public static IServiceCollection AddOrderInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(_ =>
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
            return connection;
        });
        services.AddDbContext<OrderDbContext>((sp, options) =>
            options.UseSqlite(sp.GetRequiredService<SqliteConnection>()));
        return services;
    }

    public static void InitializeDatabase(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        db.Database.EnsureCreated();
        if (!db.Products.Any())
        {
            db.Products.AddRange(SeedData.Products());
            db.SaveChanges();
        }
    }
}

public static class SeedData
{
    public const string Keyboard = "KB-001";
    public const string Mouse = "MS-002";
    public const string Monitor = "MN-003";

    public static IEnumerable<Product> Products() =>
    [
        new Product(Keyboard, "Mechanical keyboard", 499m, onHand: 20),
        new Product(Mouse, "Wireless mouse", 129m, onHand: 50),
        new Product(Monitor, "27-inch monitor", 1899m, onHand: 5),
    ];
}
