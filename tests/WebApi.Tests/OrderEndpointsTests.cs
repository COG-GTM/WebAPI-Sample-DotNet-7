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
            [Theory]
        [InlineData("/orders?limit=abc", "limit")]
        [InlineData("/orders?offset=1.5", "offset")]
        [InlineData("/orders?status=1", "status")]
        [InlineData("/orders?status=pending,shipped", "status")]
        public async Task List_Rejects_Unparseable_Query_With_Field_Error(string url, string field)
        {
            var response = await NewClient().GetAsync(url);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = (await Json(response)).GetProperty("error");
            Assert.Equal("validation_failed", error.GetProperty("code").GetString());
            Assert.Equal(field, error.GetProperty("details")[0].GetProperty("field").GetString());
        }

        [Fact]
        public async Task Non_Guid_Id_Returns_404_Envelope()
        {
            var client = NewClient();

            var get = await client.GetAsync("/orders/not-a-guid");
            var patch = await client.PatchAsync("/orders/not-a-guid", JsonContent.Create(new { status = "confirmed" }));

            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
            Assert.Equal("order_not_found", (await Json(get)).GetProperty("error").GetProperty("code").GetString());
            Assert.Equal(HttpStatusCode.NotFound, patch.StatusCode);
        }

        [Theory]
        [InlineData("{\"customer_id\":\"a1b2c3d4-0000-4000-8000-000000000001\",\"currency\":\"USD\",\"lines\":[{\"sku\":\"S\",\"quantity\":1}]}", "lines[0].unit_price")]
        [InlineData("{\"customer_id\":\"a1b2c3d4-0000-4000-8000-000000000001\",\"currency\":\"USD\",\"lines\":[null]}", "lines[0]")]
        [InlineData("{\"customer_id\":\"a1b2c3d4-0000-4000-8000-000000000001\",\"currency\":\"USD\",\"lines\":[{\"sku\":\"S\",\"quantity\":2147483647,\"unit_price\":79228162514264337593543950335}]}", "lines")]
        public async Task Post_Rejects_Incomplete_Or_Out_Of_Range_Lines(string json, string field)
        {
            var client = NewClient();

            var response = await client.PostAsync("/orders", new StringContent(json, Encoding.UTF8, "application/json"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(field, (await Json(response)).GetProperty("error").GetProperty("details")[0].GetProperty("field").GetString());
            Assert.Equal("3", (await client.GetAsync("/orders")).Headers.GetValues("X-Total-Count").Single());
        }

        [Fact]
        public async Task Malformed_Json_Message_Does_Not_Leak_Internals()
        {
            var response = await NewClient().PostAsync("/orders", new StringContent("{\"lines\": 5}", Encoding.UTF8, "application/json"));

            var message = (await Json(response)).GetProperty("error").GetProperty("message").GetString()!;
            Assert.DoesNotContain("Application.Dtos", message);
        }
            [Fact]
        public async Task List_Accepts_Whitespace_Padded_Pagination()
        {
            var response = await NewClient().GetAsync("/orders?limit=%201%20&offset=%200");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(1, (await Json(response)).GetArrayLength());
        }

        [Fact]
        public async Task Post_With_Too_Many_Lines_Returns_Single_Error()
        {
            var lines = Enumerable.Range(0, 501).Select(_ => (object?)null).ToArray();
            var body = new { customer_id = Guid.NewGuid(), currency = "USD", lines };

            var response = await NewClient().PostAsJsonAsync("/orders", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var details = (await Json(response)).GetProperty("error").GetProperty("details");
            Assert.Equal(1, details.GetArrayLength());
            Assert.Equal("lines", details[0].GetProperty("field").GetString());
        }
            [Fact]
        public async Task Swagger_Advertises_Integer_And_Uuid_Parameters()
        {
            var paths = (await Json(await NewClient().GetAsync("/swagger/v1/swagger.json"))).GetProperty("paths");

            JsonElement Schema(string path, string verb, string name) => paths.GetProperty(path).GetProperty(verb)
                .GetProperty("parameters").EnumerateArray().Single(p => p.GetProperty("name").GetString() == name).GetProperty("schema");

            Assert.Equal("integer", Schema("/orders", "get", "limit").GetProperty("type").GetString());
            Assert.Equal("integer", Schema("/orders", "get", "offset").GetProperty("type").GetString());
            Assert.Equal("uuid", Schema("/orders/{id}", "get", "id").GetProperty("format").GetString());
            Assert.Equal("uuid", Schema("/orders/{id}", "patch", "id").GetProperty("format").GetString());
        }
    }
}
