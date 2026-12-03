using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace WebApi.Orders
{
    /// <summary>
    /// Documents an order handler's JSON body. Accepts&lt;T&gt;() is not used because accepts metadata makes routing
    /// reject other content types with an empty 415 before the handler can return Play's error body.
    /// </summary>
    public sealed record OrderRequestBody(Type Type);

    public sealed class OrderRequestBodyFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var body = context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<OrderRequestBody>().FirstOrDefault();
            if (body is null) return;

            var schema = context.SchemaGenerator.GenerateSchema(body.Type, context.SchemaRepository);
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content =
                {
                    [PlayJson.ContentType] = new OpenApiMediaType { Schema = schema },
                    ["text/json"] = new OpenApiMediaType { Schema = schema }
                }
            };
        }
    }
}
