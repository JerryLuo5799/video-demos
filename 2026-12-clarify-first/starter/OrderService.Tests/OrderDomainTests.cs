using OrderService.Domain;

namespace OrderService.Tests;

public class OrderDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static Order NewOrder()
    {
        var (order, error) = Order.Place("cust-1", [new OrderLine("KB-001", 2, 499m)], Now);
        Assert.Null(error);
        return order!;
    }

    [Fact]
    public void Place_rejects_empty_order()
    {
        var (order, error) = Order.Place("cust-1", [], Now);

        Assert.Null(order);
        Assert.Equal(OrderErrors.EmptyOrder, error);
    }

    [Fact]
    public void Place_rejects_non_positive_quantity()
    {
        var (_, error) = Order.Place("cust-1", [new OrderLine("KB-001", 0, 499m)], Now);

        Assert.Equal(OrderErrors.InvalidQuantity, error);
    }

    [Fact]
    public void Pay_moves_order_to_paid_and_records_payment()
    {
        var order = NewOrder();

        var result = order.Pay("pay-1", 998m, Now.AddMinutes(5));

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Single(order.Payments);
    }

    [Fact]
    public void Pay_with_same_reference_twice_is_a_no_op()
    {
        var order = NewOrder();
        order.Pay("pay-1", 998m, Now);

        var again = order.Pay("pay-1", 998m, Now.AddMinutes(1));

        Assert.True(again.IsSuccess);
        Assert.Single(order.Payments);
    }

    [Fact]
    public void Pay_rejects_wrong_amount()
    {
        var order = NewOrder();

        var result = order.Pay("pay-1", 1m, Now);

        Assert.Equal(OrderErrors.AmountMismatch, result.Error);
        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Fact]
    public void Ship_requires_paid_order()
    {
        var order = NewOrder();

        var result = order.Ship("trk-1", Now);

        Assert.Equal(OrderErrors.NotShippable, result.Error);
    }

    [Fact]
    public void Ship_twice_with_same_tracking_number_is_a_no_op()
    {
        var order = NewOrder();
        order.Pay("pay-1", 998m, Now);
        order.Ship("trk-1", Now);

        Assert.True(order.Ship("trk-1", Now).IsSuccess);
        Assert.Equal(OrderErrors.AlreadyShipped, order.Ship("trk-2", Now).Error);
    }

    [Fact]
    public void Shipped_order_cannot_be_paid_again()
    {
        var order = NewOrder();
        order.Pay("pay-1", 998m, Now);
        order.Ship("trk-1", Now);

        Assert.Equal(OrderErrors.NotPayable, order.Pay("pay-2", 998m, Now).Error);
    }
}

public class ProductTests
{
    [Fact]
    public void Reserve_reduces_available_but_not_on_hand()
    {
        var product = new Product("KB-001", "Keyboard", 499m, onHand: 10);

        Assert.True(product.Reserve(3).IsSuccess);

        Assert.Equal(10, product.OnHand);
        Assert.Equal(7, product.Available);
    }

    [Fact]
    public void Reserve_more_than_available_fails()
    {
        var product = new Product("KB-001", "Keyboard", 499m, onHand: 2);

        Assert.Equal("out_of_stock", product.Reserve(3).Error!.Code);
    }

    [Fact]
    public void Release_gives_reserved_stock_back()
    {
        var product = new Product("KB-001", "Keyboard", 499m, onHand: 10);
        product.Reserve(4);

        product.Release(4);

        Assert.Equal(10, product.Available);
    }

    [Fact]
    public void CommitReservation_moves_stock_out_of_the_warehouse()
    {
        var product = new Product("KB-001", "Keyboard", 499m, onHand: 10);
        product.Reserve(4);

        product.CommitReservation(4);

        Assert.Equal(6, product.OnHand);
        Assert.Equal(0, product.Reserved);
    }
}
