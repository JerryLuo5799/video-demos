using System.Text.Json.Serialization;
using OrderService.Api.Orders;
using OrderService.Api.Products;
using OrderService.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOrderInfrastructure();
builder.Services.AddScoped<OrderHandlers>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

InfrastructureSetup.InitializeDatabase(app.Services);

app.MapOrderEndpoints();
app.MapProductEndpoints();

app.Run();

public partial class Program;
