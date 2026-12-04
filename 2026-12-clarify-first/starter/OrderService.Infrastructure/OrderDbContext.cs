using Microsoft.EntityFrameworkCore;
using OrderService.Domain;

namespace OrderService.Infrastructure;

public sealed class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(order =>
        {
            order.HasKey(o => o.Id);
            order.Property(o => o.CustomerId).IsRequired();
            order.Property(o => o.Status).HasConversion<string>();
            order.Ignore(o => o.Total);

            order.OwnsMany(o => o.Lines, line =>
            {
                line.ToTable("OrderLines");
                line.WithOwner().HasForeignKey("OrderId");
                line.Property<int>("Id");
                line.HasKey("Id");
                line.Ignore(l => l.LineTotal);
            });
            order.Navigation(o => o.Lines).HasField("_lines");

            order.OwnsMany(o => o.Payments, payment =>
            {
                payment.ToTable("Payments");
                payment.WithOwner().HasForeignKey("OrderId");
                payment.Property<int>("Id");
                payment.HasKey("Id");
            });
            order.Navigation(o => o.Payments).HasField("_payments");
        });

        modelBuilder.Entity<Product>(product =>
        {
            product.HasKey(p => p.Sku);
            product.Ignore(p => p.Available);
        });
    }
}
