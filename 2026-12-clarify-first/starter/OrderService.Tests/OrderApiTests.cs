using System.Net;
using System.Net.Http.Json;
using OrderService.Api;
using OrderService.Api.Orders;
using OrderService.Api.Products;
using OrderService.Domain;
using OrderService.Infrastructure;

namespace OrderService.Tests;

public class OrderApiTests : IDisposable
{
    private readonly TestApp _app = new();
    private readonly HttpClient _client;

    public OrderApiTests()
    {
        _client = _app.CreateClient();
    }

    public void Dispose() => _app.Dispose();

    private async Task<ProductDto> ProductAsync(string sku) =>
        (await _client.GetFromJsonAsync<ProductDto>($"/products/{sku}", TestApp.Json))!;

    [Fact]
    public async Task Placing_an_order_reserves_stock()
    {
        var order = await _app.PlaceAsync(_client, (SeedData.Keyboard, 2), (SeedData.Mouse, 1));

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(2 * 499m + 129m, order.Total);
        Assert.Equal(18, (await ProductAsync(SeedData.Keyboard)).Available);
        Assert.Equal(20, (await ProductAsync(SeedData.Keyboard)).OnHand);
    }

    [Fact]
    public async Task Order_that_cannot_be_reserved_is_rejected_and_reserves_nothing()
    {
        var request = new PlaceOrderRequest("cust-1", [new(SeedData.Keyboard, 2), new(SeedData.Monitor, 99)]);

        var response = await _client.PostAsJsonAsync("/orders", request, TestApp.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(TestApp.Json);
        Assert.Equal("out_of_stock", error!.Code);
        Assert.Equal(20, (await ProductAsync(SeedData.Keyboard)).Available);
    }

    [Fact]
    public async Task Paying_records_payment_with_current_time()
    {
        var order = await _app.PlaceAsync(_client, (SeedData.Keyboard, 1));
        _app.Clock.Advance(TimeSpan.FromMinutes(7));

        var paid = await _app.PayAsync(_client, order);

        Assert.Equal(OrderStatus.Paid, paid.Status);
        Assert.Equal(TestApp.Start.AddMinutes(7), paid.PaidAt);
        Assert.Equal(499m, Assert.Single(paid.Payments).Amount);
    }

    [Fact]
    public async Task Paying_twice_with_same_reference_records_one_payment()
    {
        var order = await _app.PlaceAsync(_client, (SeedData.Keyboard, 1));
        await _app.PayAsync(_client, order);

        var again = await _app.PayAsync(_client, order);

        Assert.Single(again.Payments);
    }

    [Fact]
    public async Task Shipping_commits_the_reservation()
    {
        var order = await _app.PlaceAsync(_client, (SeedData.Keyboard, 3));
        order = await _app.PayAsync(_client, order);

        var shipped = await _app.ShipAsync(_client, order);

        Assert.Equal(OrderStatus.Shipped, shipped.Status);
        var keyboard = await ProductAsync(SeedData.Keyboard);
        Assert.Equal(17, keyboard.OnHand);
        Assert.Equal(0, keyboard.Reserved);
    }

    [Fact]
    public async Task Shipping_twice_does_not_move_stock_twice()
    {
        var order = await _app.PlaceAsync(_client, (SeedData.Keyboard, 3));
        order = await _app.PayAsync(_client, order);
        await _app.ShipAsync(_client, order);

        await _app.ShipAsync(_client, order);

        Assert.Equal(17, (await ProductAsync(SeedData.Keyboard)).OnHand);
    }

    [Fact]
    public async Task Shipping_unpaid_order_is_a_conflict()
    {
        var order = await _app.PlaceAsync(_client, (SeedData.Keyboard, 1));

        var response = await _client.PostAsJsonAsync($"/orders/{order.Id}/ship", new ShipOrderRequest("trk-1"), TestApp.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_order_is_not_found()
    {
        var response = await _client.GetAsync($"/orders/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
