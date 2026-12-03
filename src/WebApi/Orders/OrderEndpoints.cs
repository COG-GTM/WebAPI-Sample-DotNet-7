using System.Text.Json;
using Application.Dtos;
using Application.Service;
using Application.Service.Interfaces;
using Domain.Entities;
using Domain.Interfaces;
using Infrastructure.Repositories;
using Microsoft.Net.Http.Headers;

namespace WebApi.Orders
{
    /// <summary>
    /// Minimal API port of the Play routes:
    ///   GET   /orders          OrdersController.list(status: Option[String], customerId: Option[String], offset: Int ?= 0, limit: Int ?= 20)
    ///   POST  /orders          OrdersController.create
    ///   GET   /orders/:id      OrdersController.show(id: java.util.UUID)
    ///   PATCH /orders/:id      OrdersController.update(id: java.util.UUID)
    /// </summary>
    public static class OrderEndpoints
    {
        public const int DefaultLimit = 20;
        public const int MaxLimit = 100;
        public const string TotalCountHeader = "X-Total-Count";

        // Play's default play.http.parser.maxMemoryBuffer for the JSON body parser.
        public const int MaxBodyBytes = 100 * 1024;

        public static IServiceCollection AddOrders(this IServiceCollection services)
        {
            services.AddSingleton<InMemoryOrderRepository>();
            services.AddSingleton<IOrderRepository>(sp => sp.GetRequiredService<InMemoryOrderRepository>());
            services.AddScoped<IOrderService, OrderService>();
            return services;
        }

        public static RouteGroupBuilder MapOrderEndpoints(this IEndpointRouteBuilder routes)
        {
            var group = routes.MapGroup("/orders")
                .WithTags("Orders")
                .AddEndpointFilter(async (context, next) =>
                {
                    try
                    {
                        return await next(context);
                    }
                    catch (Exception ex)
                    {
                        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                            .CreateLogger(typeof(OrderEndpoints)).LogError(ex, "Unhandled error in orders endpoint");
                        return PlayErrors.InternalServerError("Internal server error");
                    }
                });

            group.MapGet("/", List).WithName("ListOrders")
                .WithOpenApi(op =>
                {
                    op.Parameters.Add(QueryParameter("status", "string", "pending | confirmed | shipped | delivered | cancelled"));
                    op.Parameters.Add(QueryParameter("customerId", "string", "Exact customer id"));
                    op.Parameters.Add(QueryParameter("offset", "integer", "Default 0"));
                    op.Parameters.Add(QueryParameter("limit", "integer", $"Default {DefaultLimit}, max {MaxLimit}"));
                    return op;
                })
                .Produces<IReadOnlyList<OrderDto>>(StatusCodes.Status200OK, PlayJson.ContentType)
                .WithMetadata(new OrderResponseHeader(StatusCodes.Status200OK, TotalCountHeader, "integer", "Number of orders matching the filters"))
                .Produces<PlayErrorBody>(StatusCodes.Status400BadRequest, PlayJson.ContentType);
            group.MapPost("/", Create).WithName("CreateOrder")
                .WithMetadata(new OrderRequestBody(typeof(CreateOrderRequest)))
                .Produces<OrderDto>(StatusCodes.Status201Created, PlayJson.ContentType)
                .WithMetadata(new OrderResponseHeader(StatusCodes.Status201Created, "Location", "string", "/orders/{id} of the created order"))
                .Produces<PlayErrorBody>(StatusCodes.Status400BadRequest, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status413RequestEntityTooLarge, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status415UnsupportedMediaType, PlayJson.ContentType);
            group.MapGet("/{id}", Show).WithName("GetOrder")
                .Produces<OrderDto>(StatusCodes.Status200OK, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status400BadRequest, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status404NotFound, PlayJson.ContentType);
            group.MapPatch("/{id}", Update).WithName("UpdateOrder")
                .WithMetadata(new OrderRequestBody(typeof(PatchOrderRequest)))
                .Produces<OrderDto>(StatusCodes.Status200OK, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status400BadRequest, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status404NotFound, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status409Conflict, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status413RequestEntityTooLarge, PlayJson.ContentType)
                .Produces<PlayErrorBody>(StatusCodes.Status415UnsupportedMediaType, PlayJson.ContentType);

            // Play's router has no handler for other methods on these paths, so it answers 404 (not 405).
            group.MapMethods("/", new[] { "PUT", "DELETE", "PATCH", "OPTIONS", "TRACE" }, NoRoute).ExcludeFromDescription();
            group.MapMethods("/{id}", new[] { "PUT", "DELETE", "POST", "OPTIONS", "TRACE" }, NoRoute).ExcludeFromDescription();
            return group;
        }

        private static IResult RequestEntityTooLarge() =>
            PlayErrors.Error(StatusCodes.Status413RequestEntityTooLarge, "Request Entity Too Large");

        private static IResult NoRoute() => PlayErrors.NotFound("");

        private static Microsoft.OpenApi.Models.OpenApiParameter QueryParameter(string name, string type, string description) => new()
        {
            Name = name,
            In = Microsoft.OpenApi.Models.ParameterLocation.Query,
            Required = false,
            Description = description,
            Schema = new Microsoft.OpenApi.Models.OpenApiSchema { Type = type }
        };

        private static async Task<IResult> List(HttpContext http, IOrderService orders)
        {
            var query = http.Request.Query;

            OrderStatus? status = null;
            // Like Play's QueryStringBindable, a repeated key binds to its first value.
            if (query.TryGetValue("status", out var statusValues))
            {
                var statusValue = statusValues[0];
                if (!OrderPayloads.TryParseStatus(statusValue, out var parsed))
                    return PlayErrors.BadRequest($"Cannot parse parameter status as OrderStatus: unknown value \"{statusValue}\"");
                status = parsed;
            }

            string? customerId = query.TryGetValue("customerId", out var customerValues) ? customerValues[0] : null;

            if (!TryReadInt(query, "offset", 0, out var offset, out var offsetError)) return offsetError!;
            if (!TryReadInt(query, "limit", DefaultLimit, out var limit, out var limitError)) return limitError!;
            if (offset < 0) return PlayErrors.BadRequest("offset must be greater than or equal to 0");
            if (limit < 1 || limit > MaxLimit) return PlayErrors.BadRequest($"limit must be between 1 and {MaxLimit}");

            var page = await orders.List(status, customerId, offset, limit);
            http.Response.Headers[TotalCountHeader] = page.Total.ToString();
            return PlayJson.Json(page.Orders);
        }

        private static async Task<IResult> Create(HttpContext http, IOrderService orders)
        {
            var (body, error) = await ReadJsonBody(http.Request);
            if (error is not null) return error;

            var payloads = new OrderPayloads();
            var request = payloads.ReadCreate(body!.Value);
            if (request is null) return PlayErrors.BadRequest("Invalid order payload", payloads.Errors);

            var created = await orders.Create(request);
            http.Response.Headers.Location = $"/orders/{created.Id}";
            return PlayJson.Json(created, StatusCodes.Status201Created);
        }

        private static async Task<IResult> Show(string id, IOrderService orders)
        {
            if (!TryParseId(id, out var orderId, out var error)) return error!;

            var order = await orders.GetById(orderId);
            return order is null ? NotFound(orderId) : PlayJson.Json(order);
        }

        private static async Task<IResult> Update(string id, HttpContext http, IOrderService orders)
        {
            if (!TryParseId(id, out var orderId, out var idError)) return idError!;

            var (body, error) = await ReadJsonBody(http.Request);
            if (error is not null) return error;

            var payloads = new OrderPayloads();
            var request = payloads.ReadPatch(body!.Value);
            if (request is null) return PlayErrors.BadRequest("Invalid order payload", payloads.Errors);

            var result = await orders.Patch(orderId, request);
            return result.Outcome switch
            {
                OrderUpdateOutcome.Updated => PlayJson.Json(result.Order!),
                OrderUpdateOutcome.NotFound => NotFound(orderId),
                _ => PlayErrors.Conflict(result.Error!)
            };
        }

        private static IResult NotFound(Guid id) => PlayErrors.NotFound($"Order {id} not found");

        private static bool TryParseId(string raw, out Guid id, out IResult? error)
        {
            error = null;
            if (Guid.TryParseExact(raw, "D", out id)) return true;
            error = PlayErrors.BadRequest($"Cannot parse parameter id as UUID: Invalid UUID string: {raw}");
            return false;
        }

        private static bool TryReadInt(IQueryCollection query, string name, int fallback, out int value, out IResult? error)
        {
            error = null;
            value = fallback;
            if (!query.TryGetValue(name, out var values)) return true;
            var raw = values[0];
            if (int.TryParse(raw, out value)) return true;
            error = PlayErrors.BadRequest($"Cannot parse parameter {name} as Int: For input string \"{raw}\"");
            return false;
        }

        private static async Task<(JsonElement? Body, IResult? Error)> ReadJsonBody(HttpRequest request)
        {
            if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
                || !(mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                     || mediaType.MediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase)))
            {
                return (null, PlayErrors.UnsupportedMediaType("Expecting text/json or application/json body"));
            }

            if (request.ContentLength > MaxBodyBytes) return (null, RequestEntityTooLarge());

            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await request.Body.ReadAsync(chunk)) > 0)
            {
                if (buffer.Length + read > MaxBodyBytes) return (null, RequestEntityTooLarge());
                buffer.Write(chunk, 0, read);
            }

            try
            {
                buffer.Position = 0;
                using var document = await JsonDocument.ParseAsync(buffer);
                EnsureStringsDecode(document.RootElement);
                return (document.RootElement.Clone(), null);
            }
            catch (JsonException ex)
            {
                return (null, PlayErrors.BadRequest($"Invalid Json: {ex.Message}"));
            }
            catch (InvalidOperationException ex)
            {
                return (null, PlayErrors.BadRequest($"Invalid Json: {ex.Message}"));
            }
        }

        // JsonDocument defers decoding strings, so invalid UTF-8 and lone surrogate escapes
        // would otherwise surface as exceptions during validation.
        private static void EnsureStringsDecode(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    element.GetString();
                    break;
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray()) EnsureStringsDecode(item);
                    break;
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        _ = property.Name;
                        EnsureStringsDecode(property.Value);
                    }
                    break;
            }
        }
    }
}
