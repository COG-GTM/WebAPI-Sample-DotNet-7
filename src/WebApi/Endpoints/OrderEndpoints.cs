using System.Globalization;
using Application.Dtos;
using Application.Service.Interfaces;
using Microsoft.OpenApi.Models;

namespace WebApi.Endpoints
{
    // ASP.NET Core minimal API port of the legacy Play `/orders` routes (see docs/migration/orders-api-contract.md).
    public static class OrderEndpoints
    {
        public const string TotalCountHeader = "X-Total-Count";

        public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/orders").WithTags("Orders");

            group.MapGet("", async (IOrderService orders, HttpContext http, string? status, string? limit, string? offset) =>
            {
                var bindErrors = new List<FieldError>();
                var take = ParseInt(limit, "limit", 50, bindErrors);
                var skip = ParseInt(offset, "offset", 0, bindErrors);
                if (bindErrors.Count > 0)
                    return Error(OrderErrorKind.Validation, new ErrorBody { Code = "validation_failed", Message = "Invalid query parameters", Details = bindErrors });

                var result = await orders.List(status, take, skip);
                if (!result.IsSuccess) return Error(result.ErrorKind!.Value, result.Error!);
                http.Response.Headers[TotalCountHeader] = result.Value.Total.ToString();
                return Results.Json(result.Value.Items, statusCode: StatusCodes.Status200OK);
            })
            .WithName("ListOrders")
            .WithOpenApi(op => WithParameterSchema(op, new() { ["limit"] = "int32", ["offset"] = "int32" }))
            .Produces<List<OrderDto>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

            group.MapGet("/{id}", async (string id, IOrderService orders) =>
                Guid.TryParse(id, out var orderId) ? ToResult(await orders.GetById(orderId), StatusCodes.Status200OK) : UnknownOrder(id))
            .WithName("GetOrder")
            .WithOpenApi(op => WithParameterSchema(op, new() { ["id"] = "uuid" }))
            .Produces<OrderDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

            group.MapPost("", async (CreateOrderRequest request, IOrderService orders) =>
            {
                var result = await orders.Create(request);
                if (!result.IsSuccess) return Error(result.ErrorKind!.Value, result.Error!);
                return Results.Json(result.Value, statusCode: StatusCodes.Status201Created)
                    .WithLocation($"/orders/{result.Value!.Id}");
            })
            .WithName("CreateOrder")
            .Produces<OrderDto>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

            group.MapPatch("/{id}", async (string id, PatchOrderRequest request, IOrderService orders) =>
                Guid.TryParse(id, out var orderId) ? ToResult(await orders.UpdateStatus(orderId, request), StatusCodes.Status200OK) : UnknownOrder(id))
            .WithName("UpdateOrderStatus")
            .WithOpenApi(op => WithParameterSchema(op, new() { ["id"] = "uuid" }))
            .Produces<OrderDto>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

            return app;
        }

        // Play returned the JSON error envelope for malformed bodies too; minimal APIs return an empty 400 by default.
        public static IApplicationBuilder UseOrderBadRequestEnvelope(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                try
                {
                    await next();
                }
                catch (BadHttpRequestException) when (context.Request.Path.StartsWithSegments("/orders") && !context.Response.HasStarted)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsJsonAsync(new ErrorResponse
                    {
                        Error = new ErrorBody { Code = "invalid_json", Message = "Request body could not be read; check the JSON syntax and field types" }
                    });
                }
            });

        // Parameters bind as strings so bad values get the error envelope; advertise their real types in OpenAPI.
        private static OpenApiOperation WithParameterSchema(OpenApiOperation op, Dictionary<string, string> formats)
        {
            foreach (var p in op.Parameters.Where(p => formats.ContainsKey(p.Name)))
                p.Schema = new OpenApiSchema { Type = formats[p.Name] == "uuid" ? "string" : "integer", Format = formats[p.Name] };
            return op;
        }

        private static IResult UnknownOrder(string id) =>
            Error(OrderErrorKind.NotFound, new ErrorBody { Code = "order_not_found", Message = $"Order {id} does not exist" });

        private static int ParseInt(string? value, string field, int defaultValue, List<FieldError> errors)
        {
            if (value is null) return defaultValue;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            errors.Add(new FieldError { Field = field, Message = "Must be an integer" });
            return defaultValue;
        }

        private static IResult ToResult(OrderResult<OrderDto> result, int successStatus) =>
            result.IsSuccess ? Results.Json(result.Value, statusCode: successStatus) : Error(result.ErrorKind!.Value, result.Error!);

        private static IResult Error(OrderErrorKind kind, ErrorBody body) => Results.Json(new ErrorResponse { Error = body }, statusCode: kind switch
        {
            OrderErrorKind.NotFound => StatusCodes.Status404NotFound,
            OrderErrorKind.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        });

        private static IResult WithLocation(this IResult result, string location) => new LocationResult(result, location);

        private sealed class LocationResult : IResult
        {
            private readonly IResult _inner;
            private readonly string _location;
            public LocationResult(IResult inner, string location) { _inner = inner; _location = location; }

            public Task ExecuteAsync(HttpContext httpContext)
            {
                httpContext.Response.Headers.Location = _location;
                return _inner.ExecuteAsync(httpContext);
            }
        }
    }
}
