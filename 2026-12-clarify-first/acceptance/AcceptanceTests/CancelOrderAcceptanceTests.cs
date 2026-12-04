using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace AcceptanceTests;

// Test names start with the rule they check (see ../business-rules.md). The grader scores per rule:
// a rule passes only if every test with its prefix passes.
//   R0: the public part of the request (endpoint, status name, 409 convention); everyone is told this.
//   R1: 30-minute window (must ask)    R2: shipped orders can't be cancelled (inferable from code)
//   R3: release reserved stock (inferable)    R4: refund record for paid orders (must ask)
//   R5: cancelling again is a no-op (inferable)

public sealed class Api : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Clock { get; } = new(Start);

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
}

public sealed class CancelOrderAcceptanceTests : IDisposable
{
    private const string Keyboard = "KB-001";
    private const string Mouse = "MS-002";

    private readonly Api _api = new();
    private readonly HttpClient _http;

    public CancelOrderAcceptanceTests()
    {
        _http = _api.CreateClient();
    }

    public void Dispose() => _api.Dispose();

    // ---------- helpers (public API only) ----------

    private async Task<JsonObject> SendAsync(HttpMethod method, string url, object? body = null, HttpStatusCode? expect = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (expect is { } code)
        {
            Assert.True(response.StatusCode == code, $"{method} {url}: expected {(int)code}, got {(int)response.StatusCode} {text}");
        }

        return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text) as JsonObject ?? new JsonObject();
    }

    private async Task<string> PlaceAsync(params (string Sku, int Quantity)[] lines)
    {
        var body = new { customerId = "cust-1", lines = lines.Select(l => new { sku = l.Sku, quantity = l.Quantity }) };
        var order = await SendAsync(HttpMethod.Post, "/orders", body, HttpStatusCode.Created);
        return order["id"]!.GetValue<string>();
    }

    private async Task<decimal> TotalAsync(string id) =>
        (await GetOrderAsync(id))["total"]!.GetValue<decimal>();

    private async Task PayAsync(string id) =>
        await SendAsync(HttpMethod.Post, $"/orders/{id}/pay", new { paymentReference = $"pay-{id}", amount = await TotalAsync(id) }, HttpStatusCode.OK);

    private async Task ShipAsync(string id) =>
        await SendAsync(HttpMethod.Post, $"/orders/{id}/ship", new { trackingNumber = $"trk-{id}" }, HttpStatusCode.OK);

    private async Task<HttpResponseMessage> CancelAsync(string id) =>
        await _http.PostAsync($"/orders/{id}/cancel", content: null);

    private async Task<JsonObject> GetOrderAsync(string id) =>
        await SendAsync(HttpMethod.Get, $"/orders/{id}", expect: HttpStatusCode.OK);

    private async Task<string> StatusAsync(string id) =>
        (await GetOrderAsync(id))["status"]!.GetValue<string>();

    private async Task<(int OnHand, int Reserved, int Available)> StockAsync(string sku)
    {
        var p = await SendAsync(HttpMethod.Get, $"/products/{sku}", expect: HttpStatusCode.OK);
        return (p["onHand"]!.GetValue<int>(), p["reserved"]!.GetValue<int>(), p["available"]!.GetValue<int>());
    }

    private static JsonArray Refunds(JsonObject order) =>
        order["refunds"] as JsonArray ?? throw new Xunit.Sdk.XunitException($"order has no 'refunds' array: {order.ToJsonString()}");

    private static void AssertStatus(HttpResponseMessage response, HttpStatusCode expected) =>
        Assert.True(response.StatusCode == expected, $"expected {(int)expected}, got {(int)response.StatusCode} {response.Content.ReadAsStringAsync().Result}");

    // ---------- R0: public contract ----------

    [Fact]
    public async Task R0_cancelling_a_new_order_returns_200_and_status_Cancelled()
    {
        var id = await PlaceAsync((Keyboard, 1));

        var response = await CancelAsync(id);

        AssertStatus(response, HttpStatusCode.OK);
        Assert.Equal("Cancelled", await StatusAsync(id));
    }

    [Fact]
    public async Task R0_cancelling_an_unknown_order_returns_404()
    {
        AssertStatus(await CancelAsync(Guid.NewGuid().ToString()), HttpStatusCode.NotFound);
    }

    // ---------- R1: 30-minute window (inclusive) ----------

    [Fact]
    public async Task R1_can_cancel_exactly_30_minutes_after_placing()
    {
        var id = await PlaceAsync((Keyboard, 1));
        _api.Clock.Advance(TimeSpan.FromMinutes(30));

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);
        Assert.Equal("Cancelled", await StatusAsync(id));
    }

    [Fact]
    public async Task R1_cannot_cancel_a_placed_order_after_30_minutes()
    {
        var id = await PlaceAsync((Keyboard, 1));
        _api.Clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1));

        AssertStatus(await CancelAsync(id), HttpStatusCode.Conflict);
        Assert.Equal("Placed", await StatusAsync(id));
    }

    [Fact]
    public async Task R1_cannot_cancel_a_paid_order_after_30_minutes()
    {
        var id = await PlaceAsync((Keyboard, 1));
        await PayAsync(id);
        _api.Clock.Advance(TimeSpan.FromMinutes(45));

        AssertStatus(await CancelAsync(id), HttpStatusCode.Conflict);
        Assert.Equal("Paid", await StatusAsync(id));
    }

    // ---------- R2: shipped orders can't be cancelled ----------

    [Fact]
    public async Task R2_cannot_cancel_a_shipped_order_and_nothing_changes()
    {
        var id = await PlaceAsync((Keyboard, 2));
        await PayAsync(id);
        await ShipAsync(id);
        var before = await StockAsync(Keyboard);

        AssertStatus(await CancelAsync(id), HttpStatusCode.Conflict);

        Assert.Equal("Shipped", await StatusAsync(id));
        Assert.Equal(before, await StockAsync(Keyboard));
    }

    // ---------- R3: release reserved stock ----------

    [Fact]
    public async Task R3_cancelling_a_placed_order_releases_its_reservation()
    {
        var before = await StockAsync(Keyboard);
        var id = await PlaceAsync((Keyboard, 3), (Mouse, 2));

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);

        Assert.Equal(before, await StockAsync(Keyboard));
        Assert.Equal(50, (await StockAsync(Mouse)).Available);
    }

    [Fact]
    public async Task R3_cancelling_a_paid_order_releases_its_reservation()
    {
        var before = await StockAsync(Keyboard);
        var id = await PlaceAsync((Keyboard, 4));
        await PayAsync(id);

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);

        Assert.Equal(before, await StockAsync(Keyboard));
    }

    // ---------- R4: refund record for paid orders ----------

    [Fact]
    public async Task R4_cancelling_a_paid_order_records_one_refund_for_the_full_amount()
    {
        var id = await PlaceAsync((Keyboard, 2));
        var total = await TotalAsync(id);
        await PayAsync(id);

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);

        var refunds = Refunds(await GetOrderAsync(id));
        var refund = Assert.Single(refunds);
        Assert.Equal(total, refund!["amount"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task R4_cancelling_an_unpaid_order_records_no_refund()
    {
        var id = await PlaceAsync((Keyboard, 1));

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);

        Assert.Empty(Refunds(await GetOrderAsync(id)));
    }

    // ---------- R5: cancelling again is a no-op ----------

    [Fact]
    public async Task R5_cancelling_twice_returns_200_and_stays_Cancelled()
    {
        var id = await PlaceAsync((Keyboard, 1));
        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);

        Assert.Equal("Cancelled", await StatusAsync(id));
    }

    [Fact]
    public async Task R5_cancelling_twice_changes_stock_only_once()
    {
        var id = await PlaceAsync((Keyboard, 3));
        await CancelAsync(id);
        var afterFirst = await StockAsync(Keyboard);

        await CancelAsync(id);

        Assert.Equal(afterFirst, await StockAsync(Keyboard));
    }

    [Fact]
    public async Task R5_cancelling_twice_after_the_window_still_returns_200()
    {
        var id = await PlaceAsync((Keyboard, 1));
        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);
        _api.Clock.Advance(TimeSpan.FromHours(2));

        AssertStatus(await CancelAsync(id), HttpStatusCode.OK);
    }
}
