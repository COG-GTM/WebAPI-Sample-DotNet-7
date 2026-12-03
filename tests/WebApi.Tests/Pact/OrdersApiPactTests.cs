using System.Text.Json;
using Domain.Entities;
using Infrastructure.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PactNet;
using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;
using WebApi.Orders;
using Xunit.Abstractions;

namespace WebApi.Tests.Pact
{
    /// <summary>
    /// Provider verification of the orders API against the consumer pacts in Pact/pacts (one file per consumer app).
    /// Runs the real endpoints on Kestrel, because the Pact verifier needs a TCP endpoint.
    /// </summary>
    public class OrdersApiPactTests : IAsyncLifetime
    {
        public const string ProviderName = "orders-api";

        private readonly ITestOutputHelper output;
        private WebApplication? app;
        private Uri? baseUri;

        public OrdersApiPactTests(ITestOutputHelper output) => this.output = output;

        public static IEnumerable<object[]> ConsumerPacts() =>
            new[] { "storefront-web", "ops-backoffice", "partner-gateway" }.Select(c => new object[] { c });

        [Theory]
        [MemberData(nameof(ConsumerPacts))]
        public void Provider_Honours_Consumer_Pact(string consumer)
        {
            var pactFile = new FileInfo(Path.Combine(AppContext.BaseDirectory, "Pact", "pacts", $"{consumer}-{ProviderName}.json"));
            Assert.True(pactFile.Exists, $"Missing pact file {pactFile.FullName}");

            var config = new PactVerifierConfig
            {
                Outputters = new IOutput[] { new XunitOutput(output) },
                LogLevel = PactLogLevel.Information
            };

            using var verifier = new PactVerifier(config);
            verifier.ServiceProvider(ProviderName, baseUri!)
                .WithFileSource(pactFile)
                .WithProviderStateUrl(new Uri(baseUri!, "/provider-states"))
                .Verify();
        }

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddOrders();

            app = builder.Build();
            app.MapPost("/provider-states", HandleProviderState);
            app.MapOrderEndpoints();
            await app.StartAsync();
            baseUri = new Uri(app.Urls.First());
        }

        public async Task DisposeAsync()
        {
            if (app is not null) await app.DisposeAsync();
        }

        private static async Task<IResult> HandleProviderState(HttpRequest request, InMemoryOrderRepository orders)
        {
            using var document = await JsonDocument.ParseAsync(request.Body);
            var root = document.RootElement;
            var action = root.TryGetProperty("action", out var a) ? a.GetString() : "setup";
            if (action != "setup") return Results.Ok();

            orders.Clear();
            var state = root.GetProperty("state").GetString();
            switch (state)
            {
                case "no orders exist":
                    break;
                case "an order exists":
                    var parameters = root.GetProperty("params");
                    OrderPayloads.TryParseStatus(parameters.GetProperty("status").GetString(), out var status);
                    var timestamp = new DateTime(2026, 11, 1, 9, 30, 0, DateTimeKind.Utc);
                    await orders.Add(new Order
                    {
                        Id = parameters.GetProperty("id").GetGuid(),
                        CustomerId = "cust-42",
                        Currency = "USD",
                        Status = status,
                        Items = new()
                        {
                            new OrderLine { Sku = "SKU-1001", Quantity = 2, UnitPrice = 19.99m },
                            new OrderLine { Sku = "SKU-2002", Quantity = 1, UnitPrice = 5.5m }
                        },
                        CreatedAt = timestamp,
                        UpdatedAt = timestamp
                    });
                    break;
                default:
                    return Results.BadRequest($"Unknown provider state '{state}'");
            }
            return Results.Ok();
        }

        private sealed class XunitOutput : IOutput
        {
            private readonly ITestOutputHelper output;
            public XunitOutput(ITestOutputHelper output) => this.output = output;
            public void WriteLine(string line) => output.WriteLine(line);
        }
    }
}
