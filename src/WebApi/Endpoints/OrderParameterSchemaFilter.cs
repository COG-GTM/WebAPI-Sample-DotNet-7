using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace WebApi.Endpoints
{
    // Order route and query values bind as strings so bad values get the error envelope; advertise their real types.
    public sealed class OrderParameterSchemaFilter : IOperationFilter
    {
        private static readonly Dictionary<string, OpenApiSchema> Schemas = new()
        {
            ["id"] = new OpenApiSchema { Type = "string", Format = "uuid" },
            ["limit"] = new OpenApiSchema { Type = "integer", Format = "int32", Default = new Microsoft.OpenApi.Any.OpenApiInteger(50) },
            ["offset"] = new OpenApiSchema { Type = "integer", Format = "int32", Default = new Microsoft.OpenApi.Any.OpenApiInteger(0) }
        };

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            if (context.ApiDescription.RelativePath?.StartsWith("orders", StringComparison.OrdinalIgnoreCase) != true) return;
            foreach (var parameter in operation.Parameters)
                if (Schemas.TryGetValue(parameter.Name, out var schema)) parameter.Schema = schema;
        }
    }
}
