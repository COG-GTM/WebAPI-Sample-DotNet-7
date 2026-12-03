using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WebApi.Tests
{
    public class OrderEndpointsTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private const string PendingOrderId = "3f2b8c1e-0a4d-4c6e-9b7a-1d2e3f4a5b60";
        private const string DeliveredOrderId = "b5e6f708-1920-4a3b-9c4d-5e6f7a8b9c0d";
        private readonly WebApplicationFactory<Program> _factory;

        public OrderEndpointsTests(WebApplicationFactory<Program> factory)
        {
            _factory = factory;
        }

        private HttpClient NewClient() =>
            _factory.WithWebHostBuilder(_ => { }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

        private static async Task<JsonElement> Json(HttpResponseMessage response) =>
            JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        [Fact]
        public async Task List_Returns_Seeded_Orders_With_Total_Header_And_Snake_Case()
        {
            var response = await NewClient().GetAsync("/orders");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal("3", response.Headers.GetValues("X-Total-Count").Single());
            var first = (await Json(response))[0];
            Assert.Equal(PendingOrderId, first.GetProperty("id").GetString());
            Assert.Equal("pending", first.GetProperty("status").GetString());
            Assert.Equal(45.48m, first.GetProperty("total_amount").GetDecimal());
            Assert.True(first.TryGetProperty("customer_id", out _));
            Assert.True(first.GetProperty("lines")[0].TryGetProperty("unit_price", out _));
        }

        [Fact]
        public async Task List_Filters_By_Status_And_Paginates()
        {
            var client = NewClient();

            var shipped = await client.GetAsync("/orders?status=shipped");
            Assert.Equal("1", shipped.Headers.GetValues("X-Total-Count").Single());
            Assert.Equal("shipped", (await Json(shipped))[0].GetProperty("status").GetString());

            var page = await client.GetAsync("/orders?limit=1&offset=1");
            Assert.Equal(1, (await Json(page)).GetArrayLength());
        }

        [Fact]
        public async Task List_With_Unknown_Status_Returns_Validation_Envelope()
        {
            var response = await NewClient().GetAsync("/orders?status=lost");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = (await Json(response)).GetProperty("error");
            Assert.Equal("validation_failed", error.GetProperty("code").GetString());
            Assert.Equal("status", error.GetProperty("details")[0].GetProperty("field").GetString());
        }

        [Fact]
        public async Task Get_Unknown_Id_Returns_404_Envelope()
        {
            var response = await NewClient().GetAsync($"/orders/{Guid.NewGuid()}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            var error = (await Json(response)).GetProperty("error");
            Assert.Equal("order_not_found", error.GetProperty("code").GetString());
            Assert.False(error.TryGetProperty("details", out _));
        }

        [Fact]
        public async Task Post_Creates_Order_With_201_And_Location_Then_Get_Returns_It()
        {
            var client = NewClient();
            var body = new { customer_id = Guid.NewGuid(), currency = "EUR", lines = new[] { new { sku = "SKU-9", quantity = 3, unit_price = 0.125m } } };

            var created = await client.PostAsJsonAsync("/orders", body);

            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var order = await Json(created);
            var id = order.GetProperty("id").GetString();
            Assert.Equal($"/orders/{id}", created.Headers.Location!.OriginalString);
            Assert.Equal("pending", order.GetProperty("status").GetString());
            Assert.Equal(0.38m, order.GetProperty("total_amount").GetDecimal());

            var fetched = await client.GetAsync($"/orders/{id}");
            Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        }

        [Fact]
        public async Task Post_Invalid_Body_Returns_Field_Errors()
        {
            var body = new { currency = "usd", lines = new[] { new { sku = "", quantity = 0, unit_price = -1m } } };

            var response = await NewClient().PostAsJsonAsync("/orders", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var fields = (await Json(response)).GetProperty("error").GetProperty("details").EnumerateArray()
                .Select(d => d.GetProperty("field").GetString()).ToList();
            Assert.Equal(new[] { "customer_id", "currency", "lines[0].sku", "lines[0].quantity", "lines[0].unit_price" }, fields);
        }

        [Fact]
        public async Task Post_Malformed_Json_Returns_Invalid_Json_Envelope()
        {
            var response = await NewClient().PostAsync("/orders", new StringContent("{not json", Encoding.UTF8, "application/json"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("invalid_json", (await Json(response)).GetProperty("error").GetProperty("code").GetString());
        }

        [Fact]
        public async Task Patch_Valid_Transition_Returns_Updated_Order()
        {
            var client = NewClient();
            var created = await Json(await client.PostAsJsonAsync("/orders",
                new { customer_id = Guid.NewGuid(), currency = "USD", lines = new[] { new { sku = "SKU-1", quantity = 1, unit_price = 1m } } }));
            var id = created.GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", JsonContent.Create(new { status = "confirmed" }));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("confirmed", (await Json(response)).GetProperty("status").GetString());
        }

        [Fact]
        public async Task Patch_Invalid_Transition_Returns_409()
        {
            var response = await NewClient().PatchAsync($"/orders/{DeliveredOrderId}", JsonContent.Create(new { status = "pending" }));

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("invalid_status_transition", (await Json(response)).GetProperty("error").GetProperty("code").GetString());
        }

        [Fact]
        public async Task Patch_Unknown_Order_Returns_404()
        {
            var response = await NewClient().PatchAsync($"/orders/{Guid.NewGuid()}", JsonContent.Create(new { status = "confirmed" }));

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }
}
