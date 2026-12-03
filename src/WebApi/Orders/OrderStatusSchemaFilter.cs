using Domain.Entities;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace WebApi.Orders
{
    /// <summary>Documents OrderStatus as the lower-case strings PlayJson reads and writes, not Swashbuckle's integer default.</summary>
    public sealed class OrderStatusSchemaFilter : ISchemaFilter
    {
        public void Apply(OpenApiSchema schema, SchemaFilterContext context)
        {
            if (context.Type != typeof(OrderStatus)) return;

            schema.Type = "string";
            schema.Format = null;
            schema.Enum = Enum.GetNames<OrderStatus>()
                .Select(name => (IOpenApiAny)new OpenApiString(name.ToLowerInvariant()))
                .ToList();
        }
    }
}
