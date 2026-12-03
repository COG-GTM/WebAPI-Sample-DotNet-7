using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WebApi.Tests
{
    public class OrderEndpointsTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient client;

        public OrderEndpointsTests(WebApplicationFactory<Program> factory)
        {
            client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        }

        private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

        private static string NewOrderJson(string customerId) =>
            $$"""{"customerId":"{{customerId}}","currency":"USD","items":[{"sku":"SKU-1001","quantity":2,"unitPrice":19.99},{"sku":"SKU-2002","quantity":1,"unitPrice":5.5}]}""";

        private static async Task<JsonElement> Body(HttpResponseMessage response) =>
            JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        private static void AssertPlayJson(HttpResponseMessage response) =>
            Assert.Equal("application/json", response.Content.Headers.ContentType?.ToString());

        private static async Task<JsonElement> AssertPlayError(HttpResponseMessage response, HttpStatusCode status, string message)
        {
            Assert.Equal(status, response.StatusCode);
            AssertPlayJson(response);
            var error = (await Body(response)).GetProperty("error");
            Assert.Equal(JsonValueKind.Number, error.GetProperty("requestId").ValueKind);
            Assert.Equal(message, error.GetProperty("message").GetString());
            return error;
        }

        private async Task<JsonElement> CreateOrder(string customerId)
        {
            var response = await client.PostAsync("/orders", Json(NewOrderJson(customerId)));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return await Body(response);
        }

        [Fact]
        public async Task Post_Creates_Order_With_201_Location_And_Body()
        {
            var response = await client.PostAsync("/orders", Json(NewOrderJson("cust-post")));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            AssertPlayJson(response);
            var body = await Body(response);
            var id = body.GetProperty("id").GetGuid();
            Assert.Equal($"/orders/{id}", response.Headers.Location?.OriginalString);
            Assert.Equal("cust-post", body.GetProperty("customerId").GetString());
            Assert.Equal("pending", body.GetProperty("status").GetString());
            Assert.Equal("USD", body.GetProperty("currency").GetString());
            Assert.Equal(45.48m, body.GetProperty("total").GetDecimal());
            Assert.Equal(2, body.GetProperty("items").GetArrayLength());
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", body.GetProperty("createdAt").GetString());
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", body.GetProperty("updatedAt").GetString());
        }

        [Fact]
        public async Task Post_Invalid_Payload_Returns_400_With_JsError_Details()
        {
            var response = await client.PostAsync("/orders",
                Json("""{"currency":"usd","items":[{"sku":"","quantity":0,"unitPrice":"free"}]}"""));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            var details = error.GetProperty("details");
            Assert.Equal("error.path.missing", details.GetProperty("obj.customerId")[0].GetProperty("msg")[0].GetString());
            Assert.Equal("error.pattern", details.GetProperty("obj.currency")[0].GetProperty("msg")[0].GetString());
            Assert.Equal("error.minLength", details.GetProperty("obj.items[0].sku")[0].GetProperty("msg")[0].GetString());
            Assert.Equal("error.min", details.GetProperty("obj.items[0].quantity")[0].GetProperty("msg")[0].GetString());
            Assert.Equal(1, details.GetProperty("obj.items[0].quantity")[0].GetProperty("args")[0].GetInt32());
            Assert.Equal("error.expected.jsnumber", details.GetProperty("obj.items[0].unitPrice")[0].GetProperty("msg")[0].GetString());
        }

        [Fact]
        public async Task Post_Currency_With_Trailing_Newline_Returns_400()
        {
            var response = await client.PostAsync("/orders",
                Json("""{"customerId":"c","currency":"USD\n","items":[{"sku":"S","quantity":1,"unitPrice":1}]}"""));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            Assert.Equal("error.pattern", error.GetProperty("details").GetProperty("obj.currency")[0].GetProperty("msg")[0].GetString());
        }

        [Fact]
        public async Task Post_Unit_Price_Above_Max_Returns_400_And_Stores_Nothing()
        {
            var customer = $"cust-overflow-{Guid.NewGuid():N}";
            var response = await client.PostAsync("/orders",
                Json($$"""{"customerId":"{{customer}}","currency":"USD","items":[{"sku":"A","quantity":2147483647,"unitPrice":79228162514264337593543950335}]}"""));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            Assert.Equal("error.max", error.GetProperty("details").GetProperty("obj.items[0].unitPrice")[0].GetProperty("msg")[0].GetString());
            Assert.Equal(0, (await Body(await client.GetAsync($"/orders?customerId={customer}"))).GetArrayLength());
        }

        [Fact]
        public async Task Post_Max_Quantity_And_Price_Totals_Without_Overflow()
        {
            var items = string.Join(",", Enumerable.Repeat("""{"sku":"A","quantity":2147483647,"unitPrice":1000000000}""", 100));
            var response = await client.PostAsync("/orders", Json($$"""{"customerId":"c","currency":"USD","items":[{{items}}]}"""));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        [Fact]
        public async Task Post_Too_Many_Items_Returns_400()
        {
            var items = string.Join(",", Enumerable.Repeat("""{"sku":"","quantity":0,"unitPrice":-1}""", 101));
            var response = await client.PostAsync("/orders", Json($$"""{"customerId":"c","currency":"USD","items":[{{items}}]}"""));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            var details = error.GetProperty("details");
            Assert.Equal("error.maxLength", details.GetProperty("obj.items")[0].GetProperty("msg")[0].GetString());
            Assert.Single(details.EnumerateObject());
        }

        [Fact]
        public async Task Post_Body_Over_Play_Buffer_Limit_Returns_413()
        {
            var padding = new string(' ', 100 * 1024);
            var response = await client.PostAsync("/orders",
                Json($$"""{"customerId":"c","currency":"USD","items":[{"sku":"S","quantity":1,"unitPrice":1}]}{{padding}}"""));

            await AssertPlayError(response, HttpStatusCode.RequestEntityTooLarge, "Request Entity Too Large");
        }

        [Fact]
        public async Task Patch_Chunked_Body_Over_Play_Buffer_Limit_Returns_413()
        {
            var id = (await CreateOrder("cust-big-patch")).GetProperty("id").GetString();
            var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes($$"""{"status":"confirmed"}{{new string(' ', 100 * 1024)}}""")));
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            var request = new HttpRequestMessage(HttpMethod.Patch, $"/orders/{id}") { Content = content };
            request.Headers.TransferEncodingChunked = true;

            var response = await client.SendAsync(request);

            await AssertPlayError(response, HttpStatusCode.RequestEntityTooLarge, "Request Entity Too Large");
        }

        [Fact]
        public async Task Post_Body_With_Utf8_Bom_Is_Accepted()
        {
            var json = Encoding.UTF8.GetBytes("""{"customerId":"c","currency":"USD","items":[{"sku":"S","quantity":1,"unitPrice":1}]}""");
            var content = new ByteArrayContent(Encoding.UTF8.GetPreamble().Concat(json).ToArray());
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            var response = await client.PostAsync("/orders", content);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        [Theory]
        [InlineData(new byte[] { 0x22, 0x63, 0xFF, 0x22 })]
        [InlineData(new byte[] { 0x22, 0x5C, 0x75, 0x64, 0x38, 0x30, 0x30, 0x22 })]
        public async Task Post_Undecodable_String_Returns_400(byte[] customerId)
        {
            var json = Encoding.UTF8.GetBytes("{\"customerId\":")
                .Concat(customerId)
                .Concat(Encoding.UTF8.GetBytes(",\"currency\":\"USD\",\"items\":[{\"sku\":\"S\",\"quantity\":1,\"unitPrice\":1}]}"))
                .ToArray();
            var content = new ByteArrayContent(json);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

            var response = await client.PostAsync("/orders", content);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.StartsWith("Invalid Json", (await Body(response)).GetProperty("error").GetProperty("message").GetString());
        }

        [Fact]
        public async Task Post_Undecodable_Property_Name_In_Ignored_Array_Returns_400()
        {
            var response = await client.PostAsync("/orders",
                Json("{\"customerId\":\"c\",\"currency\":\"USD\",\"items\":[{\"sku\":\"S\",\"quantity\":1,\"unitPrice\":1}],\"extra\":[{\"\\ud800\":1}]}"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.StartsWith("Invalid Json", (await Body(response)).GetProperty("error").GetProperty("message").GetString());
        }

        [Fact]
        public async Task Patch_Undecodable_Status_Returns_400()
        {
            var id = (await CreateOrder("cust-undecodable")).GetProperty("id").GetString();
            var response = await client.PatchAsync($"/orders/{id}", Json("{\"status\":\"\\udc00\"}"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Theory]
        [InlineData("1.0", HttpStatusCode.Created)]
        [InlineData("1e0", HttpStatusCode.Created)]
        [InlineData("1.5", HttpStatusCode.BadRequest)]
        [InlineData("2147483648", HttpStatusCode.BadRequest)]
        public async Task Post_Quantity_Accepts_Integral_Numbers_Only(string quantity, HttpStatusCode expected)
        {
            var response = await client.PostAsync("/orders",
                Json($$"""{"customerId":"c","currency":"USD","items":[{"sku":"S","quantity":{{quantity}},"unitPrice":1}]}"""));

            Assert.Equal(expected, response.StatusCode);
            if (expected == HttpStatusCode.Created)
                Assert.Equal(1, (await Body(response)).GetProperty("items")[0].GetProperty("quantity").GetInt32());
        }

        [Fact]
        public async Task Post_Empty_Items_Returns_400()
        {
            var response = await client.PostAsync("/orders", Json("""{"customerId":"c","currency":"USD","items":[]}"""));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            Assert.Equal("error.minLength", error.GetProperty("details").GetProperty("obj.items")[0].GetProperty("msg")[0].GetString());
        }

        [Fact]
        public async Task Post_Malformed_Json_Returns_400()
        {
            var response = await client.PostAsync("/orders", Json("{\"customerId\":"));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            AssertPlayJson(response);
            Assert.StartsWith("Invalid Json: ", (await Body(response)).GetProperty("error").GetProperty("message").GetString());
        }

        [Fact]
        public async Task Post_Non_Json_Content_Type_Returns_415()
        {
            var response = await client.PostAsync("/orders", new StringContent("hello", Encoding.UTF8, "text/plain"));

            await AssertPlayError(response, HttpStatusCode.UnsupportedMediaType, "Expecting text/json or application/json body");
        }

        [Fact]
        public async Task Post_Accepts_Text_Json()
        {
            var response = await client.PostAsync("/orders", new StringContent(NewOrderJson("cust-textjson"), Encoding.UTF8, "text/json"));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        [Fact]
        public async Task Get_By_Id_Returns_Order()
        {
            var created = await CreateOrder("cust-get");
            var id = created.GetProperty("id").GetString();

            var response = await client.GetAsync($"/orders/{id}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertPlayJson(response);
            Assert.Equal(created.ToString(), (await Body(response)).ToString());
        }

        [Fact]
        public async Task Get_By_Unknown_Id_Returns_404()
        {
            var id = Guid.NewGuid();

            var response = await client.GetAsync($"/orders/{id}");

            await AssertPlayError(response, HttpStatusCode.NotFound, $"Order {id} not found");
        }

        [Fact]
        public async Task Get_By_Malformed_Id_Returns_400()
        {
            var response = await client.GetAsync("/orders/not-a-uuid");

            await AssertPlayError(response, HttpStatusCode.BadRequest, "Cannot parse parameter id as UUID: Invalid UUID string: not-a-uuid");
        }

        [Fact]
        public async Task List_Filters_Pages_And_Sets_Total_Count()
        {
            var customer = $"cust-list-{Guid.NewGuid():N}";
            var first = await CreateOrder(customer);
            await CreateOrder(customer);
            await CreateOrder(customer);
            await CreateOrder("someone-else");

            var response = await client.GetAsync($"/orders?customerId={customer}&limit=2");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertPlayJson(response);
            Assert.Equal("3", Assert.Single(response.Headers.GetValues("X-Total-Count")));
            var body = await Body(response);
            Assert.Equal(2, body.GetArrayLength());
            Assert.Equal(first.GetProperty("id").GetString(), body[0].GetProperty("id").GetString());

            var secondPage = await Body(await client.GetAsync($"/orders?customerId={customer}&limit=2&offset=2"));
            Assert.Equal(1, secondPage.GetArrayLength());
        }

        [Fact]
        public async Task List_Repeated_Query_Keys_Use_First_Value()
        {
            var customer = $"cust-repeat-{Guid.NewGuid():N}";
            await CreateOrder(customer);
            await CreateOrder(customer);

            var response = await client.GetAsync($"/orders?customerId={customer}&customerId=other&status=pending&status=bogus&limit=1&limit=x&offset=0&offset=y");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("2", Assert.Single(response.Headers.GetValues("X-Total-Count")));
            Assert.Equal(1, (await Body(response)).GetArrayLength());
        }

        [Fact]
        public async Task List_Filters_By_Status()
        {
            var customer = $"cust-status-{Guid.NewGuid():N}";
            var confirmed = await CreateOrder(customer);
            await CreateOrder(customer);
            await client.PatchAsync($"/orders/{confirmed.GetProperty("id").GetString()}", Json("""{"status":"confirmed"}"""));

            var body = await Body(await client.GetAsync($"/orders?customerId={customer}&status=confirmed"));

            Assert.Equal(confirmed.GetProperty("id").GetString(), Assert.Single(body.EnumerateArray()).GetProperty("id").GetString());
        }

        [Theory]
        [InlineData("status=bogus", "Cannot parse parameter status as OrderStatus: unknown value \"bogus\"")]
        [InlineData("limit=abc", "Cannot parse parameter limit as Int: For input string \"abc\"")]
        [InlineData("offset=x", "Cannot parse parameter offset as Int: For input string \"x\"")]
        [InlineData("limit=0", "limit must be between 1 and 100")]
        [InlineData("limit=101", "limit must be between 1 and 100")]
        [InlineData("offset=-1", "offset must be greater than or equal to 0")]
        public async Task List_Invalid_Query_Returns_400(string query, string message)
        {
            var response = await client.GetAsync($"/orders?{query}");

            await AssertPlayError(response, HttpStatusCode.BadRequest, message);
        }

        [Fact]
        public async Task Patch_Status_Returns_Updated_Order()
        {
            var created = await CreateOrder("cust-patch");
            var id = created.GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", Json("""{"status":"confirmed"}"""));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertPlayJson(response);
            var body = await Body(response);
            Assert.Equal("confirmed", body.GetProperty("status").GetString());
            Assert.Equal("confirmed", (await Body(await client.GetAsync($"/orders/{id}"))).GetProperty("status").GetString());
        }

        [Fact]
        public async Task Patch_Items_Recalculates_Total()
        {
            var id = (await CreateOrder("cust-items")).GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", Json("""{"items":[{"sku":"SKU-9","quantity":4,"unitPrice":2.25}]}"""));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(9m, (await Body(response)).GetProperty("total").GetDecimal());
        }

        [Fact]
        public async Task Patch_Invalid_Transition_Returns_409()
        {
            var id = (await CreateOrder("cust-409")).GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", Json("""{"status":"delivered"}"""));

            await AssertPlayError(response, HttpStatusCode.Conflict, "Cannot transition order from pending to delivered");
        }

        [Fact]
        public async Task Patch_Unknown_Status_Value_Returns_400()
        {
            var id = (await CreateOrder("cust-enum")).GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", Json("""{"status":"Lost"}"""));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            Assert.Equal("error.expected.validenumvalue", error.GetProperty("details").GetProperty("obj.status")[0].GetProperty("msg")[0].GetString());
        }

        [Theory]
        [InlineData("1")]
        [InlineData("pending,confirmed")]
        [InlineData("Confirmed")]
        public async Task Patch_Non_Canonical_Status_Returns_400_And_Leaves_Order(string status)
        {
            var id = (await CreateOrder("cust-enum-alias")).GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", Json($$"""{"status":"{{status}}"}"""));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("pending", (await Body(await client.GetAsync($"/orders/{id}"))).GetProperty("status").GetString());
        }

        [Fact]
        public async Task List_Numeric_Status_Returns_400()
        {
            var response = await client.GetAsync("/orders?status=1");

            await AssertPlayError(response, HttpStatusCode.BadRequest, "Cannot parse parameter status as OrderStatus: unknown value \"1\"");
        }

        [Theory]
        [InlineData("PUT", "/orders")]
        [InlineData("DELETE", "/orders")]
        [InlineData("PATCH", "/orders")]
        [InlineData("PUT", "/orders/7f0c5e1e-8a51-4d55-9a0e-0b6d0b6a3c11")]
        [InlineData("DELETE", "/orders/7f0c5e1e-8a51-4d55-9a0e-0b6d0b6a3c11")]
        [InlineData("POST", "/orders/7f0c5e1e-8a51-4d55-9a0e-0b6d0b6a3c11")]
        [InlineData("TRACE", "/orders")]
        [InlineData("TRACE", "/orders/7f0c5e1e-8a51-4d55-9a0e-0b6d0b6a3c11")]
        public async Task Unrouted_Method_Returns_Play_404(string method, string path)
        {
            var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

            await AssertPlayError(response, HttpStatusCode.NotFound, "");
        }

        [Fact]
        public async Task Patch_Empty_Object_Returns_400()
        {
            var id = (await CreateOrder("cust-empty")).GetProperty("id").GetString();

            var response = await client.PatchAsync($"/orders/{id}", Json("{}"));

            var error = await AssertPlayError(response, HttpStatusCode.BadRequest, "Invalid order payload");
            Assert.Equal("error.minProperties", error.GetProperty("details").GetProperty("obj")[0].GetProperty("msg")[0].GetString());
        }

        [Fact]
        public async Task Patch_Unknown_Order_Returns_404()
        {
            var id = Guid.NewGuid();

            var response = await client.PatchAsync($"/orders/{id}", Json("""{"status":"confirmed"}"""));

            await AssertPlayError(response, HttpStatusCode.NotFound, $"Order {id} not found");
        }

        [Fact]
        public async Task Patch_Malformed_Id_Returns_400()
        {
            var response = await client.PatchAsync("/orders/123", Json("""{"status":"confirmed"}"""));

            await AssertPlayError(response, HttpStatusCode.BadRequest, "Cannot parse parameter id as UUID: Invalid UUID string: 123");
        }

        [Fact]
        public async Task Error_Request_Ids_Are_Unique()
        {
            var first = (await Body(await client.GetAsync("/orders/x"))).GetProperty("error").GetProperty("requestId").GetInt64();
            var second = (await Body(await client.GetAsync("/orders/y"))).GetProperty("error").GetProperty("requestId").GetInt64();

            Assert.NotEqual(first, second);
        }
    }
}
