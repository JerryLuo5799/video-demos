using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using OrderService.Api.Orders;

namespace OrderService.Tests;

/// <summary>An API host with its own empty database and a clock the test controls.</summary>
public sealed class TestApp : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public FakeTimeProvider Clock { get; } = new(Start);

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    public async Task<OrderDto> PlaceAsync(HttpClient client, params (string Sku, int Quantity)[] lines)
    {
        var request = new PlaceOrderRequest("cust-1", lines.Select(l => new PlaceOrderLine(l.Sku, l.Quantity)).ToList());
        var response = await client.PostAsJsonAsync("/orders", request, Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    public async Task<OrderDto> PayAsync(HttpClient client, OrderDto order, string reference = "pay-1")
    {
        var response = await client.PostAsJsonAsync($"/orders/{order.Id}/pay", new PayOrderRequest(reference, order.Total), Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    public async Task<OrderDto> ShipAsync(HttpClient client, OrderDto order, string tracking = "trk-1")
    {
        var response = await client.PostAsJsonAsync($"/orders/{order.Id}/ship", new ShipOrderRequest(tracking), Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }
}
