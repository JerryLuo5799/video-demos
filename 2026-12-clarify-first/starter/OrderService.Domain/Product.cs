namespace OrderService.Domain;

/// <summary>
/// A sellable product and its stock. Placing an order reserves stock; shipping commits the reservation;
/// releasing gives reserved stock back when an order no longer needs it. See GLOSSARY.md.
/// </summary>
public sealed class Product
{
    private Product()
    {
        Sku = "";
        Name = "";
    }

    public Product(string sku, string name, decimal unitPrice, int onHand)
    {
        Sku = sku;
        Name = name;
        UnitPrice = unitPrice;
        OnHand = onHand;
    }

    public string Sku { get; private set; }

    public string Name { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>Units physically in the warehouse.</summary>
    public int OnHand { get; private set; }

    /// <summary>Units promised to placed or paid orders that have not shipped yet.</summary>
    public int Reserved { get; private set; }

    public int Available => OnHand - Reserved;

    public DomainResult Reserve(int quantity)
    {
        if (quantity <= 0)
        {
            return DomainResult.Fail(OrderErrors.InvalidQuantity);
        }

        if (quantity > Available)
        {
            return DomainResult.Fail(StockErrors.OutOfStock(Sku));
        }

        Reserved += quantity;
        return DomainResult.Ok();
    }

    /// <summary>Gives reserved units back to available stock.</summary>
    public void Release(int quantity)
    {
        Reserved = Math.Max(0, Reserved - quantity);
    }

    /// <summary>Turns a reservation into an actual stock movement when the goods leave the warehouse.</summary>
    public void CommitReservation(int quantity)
    {
        Reserved = Math.Max(0, Reserved - quantity);
        OnHand -= quantity;
    }
}
