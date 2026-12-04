namespace OrderService.Domain;

/// <summary>A business rule violation. <see cref="Code"/> is stable and returned to API clients.</summary>
public sealed record DomainError(string Code, string Message);

/// <summary>Outcome of a domain command: either success or a single <see cref="DomainError"/>.</summary>
public readonly record struct DomainResult(DomainError? Error)
{
    public bool IsSuccess => Error is null;

    public static DomainResult Ok() => new(null);

    public static DomainResult Fail(DomainError error) => new(error);
}

public static class OrderErrors
{
    public static readonly DomainError EmptyOrder =
        new("empty_order", "An order needs at least one line.");

    public static readonly DomainError InvalidQuantity =
        new("invalid_quantity", "Quantity must be greater than zero.");

    public static readonly DomainError NotPayable =
        new("not_payable", "Only placed orders can be paid.");

    public static readonly DomainError AmountMismatch =
        new("amount_mismatch", "The payment amount must equal the order total.");

    public static readonly DomainError NotShippable =
        new("not_shippable", "Only paid orders can be shipped.");

    public static readonly DomainError AlreadyShipped =
        new("already_shipped", "The order has already been shipped with a different tracking number.");
}

public static class StockErrors
{
    public static DomainError OutOfStock(string sku) =>
        new("out_of_stock", $"Not enough stock available for {sku}.");

    public static DomainError UnknownProduct(string sku) =>
        new("unknown_product", $"No product with SKU {sku}.");
}
