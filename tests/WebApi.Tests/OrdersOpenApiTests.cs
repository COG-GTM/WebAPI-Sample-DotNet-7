using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WebApi.Tests
{
    public class OrdersOpenApiTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient client;

        public OrdersOpenApiTests(WebApplicationFactory<Program> factory) => client = factory.CreateClient();

        [Fact]
        public async Task Swagger_Documents_Order_Query_Parameters_Bodies_And_Statuses()
        {
            using var doc = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json"));
            var orders = doc.RootElement.GetProperty("paths").GetProperty("/orders");
            var item = doc.RootElement.GetProperty("paths").GetProperty("/orders/{id}");

            var listParams = orders.GetProperty("get").GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString());
            Assert.Equal(new[] { "status", "customerId", "offset", "limit" }, listParams);

            var create = orders.GetProperty("post");
            Assert.True(create.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _));
            Assert.True(create.GetProperty("responses").TryGetProperty("201", out _));
            Assert.True(create.GetProperty("responses").TryGetProperty("415", out _));
            Assert.True(create.GetProperty("responses").GetProperty("201").GetProperty("headers").TryGetProperty("Location", out _));
            Assert.True(orders.GetProperty("get").GetProperty("responses").GetProperty("200").GetProperty("headers").TryGetProperty("X-Total-Count", out _));

            var patch = item.GetProperty("patch");
            Assert.True(patch.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _));
            Assert.True(patch.GetProperty("responses").TryGetProperty("409", out _));
            Assert.True(item.GetProperty("get").GetProperty("responses").TryGetProperty("404", out _));

            var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
            foreach (var schema in new[] { "CreateOrderRequest", "PatchOrderRequest", "OrderDto", "PlayErrorBody" })
                Assert.True(schemas.TryGetProperty(schema, out _), $"missing schema {schema}");

            var createSchema = schemas.GetProperty("CreateOrderRequest");
            Assert.Equal(new[] { "currency", "customerId", "items" }, createSchema.GetProperty("required").EnumerateArray().Select(v => v.GetString()).OrderBy(v => v));
            Assert.Equal(1, createSchema.GetProperty("properties").GetProperty("items").GetProperty("minItems").GetInt32());
            var patchSchema = schemas.GetProperty("PatchOrderRequest");
            Assert.Equal(new[] { "status", "items" }, patchSchema.GetProperty("anyOf").EnumerateArray().Select(s => s.GetProperty("required")[0].GetString()));
            Assert.False(patchSchema.GetProperty("properties").GetProperty("items").TryGetProperty("nullable", out _));
            Assert.Equal("\\S", createSchema.GetProperty("properties").GetProperty("customerId").GetProperty("pattern").GetString());
            Assert.Equal("\\S", schemas.GetProperty("OrderLineDto").GetProperty("properties").GetProperty("sku").GetProperty("pattern").GetString());
            Assert.Equal(new[] { "quantity", "sku", "unitPrice" }, schemas.GetProperty("OrderLineDto").GetProperty("required").EnumerateArray().Select(v => v.GetString()).OrderBy(v => v));

            var status = schemas.GetProperty("OrderStatus");
            Assert.Equal("string", status.GetProperty("type").GetString());
            Assert.Equal(new[] { "pending", "confirmed", "shipped", "delivered", "cancelled" },
                status.GetProperty("enum").EnumerateArray().Select(v => v.GetString()));
        }
    }
}
