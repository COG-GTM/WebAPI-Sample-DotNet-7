using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace WebApi.Orders
{
    public sealed record OrderResponseHeader(int StatusCode, string Name, string Type, string Description);

    /// <summary>Documents response headers declared with <see cref="OrderResponseHeader"/> metadata.</summary>
    public sealed class OrderResponseHeaderFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            foreach (var header in context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<OrderResponseHeader>())
            {
                if (!operation.Responses.TryGetValue(header.StatusCode.ToString(), out var response)) continue;
                response.Headers[header.Name] = new OpenApiHeader
                {
                    Description = header.Description,
                    Schema = new OpenApiSchema { Type = header.Type }
                };
            }
        }
    }
}
