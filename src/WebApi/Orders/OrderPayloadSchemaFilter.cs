using Application.Dtos;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace WebApi.Orders
{
    /// <summary>Publishes the constraints <see cref="OrderPayloads"/> enforces, so the schema doesn't admit bodies the endpoints reject.</summary>
    public sealed class OrderPayloadSchemaFilter : ISchemaFilter
    {
        public void Apply(OpenApiSchema schema, SchemaFilterContext context)
        {
            if (context.Type == typeof(CreateOrderRequest))
            {
                Require(schema, "customerId", "currency", "items");
                schema.Properties["currency"].Pattern = "^[A-Z]{3}$";
                NonBlank(schema.Properties["customerId"]);
                ConstrainItems(schema.Properties["items"]);
            }
            else if (context.Type == typeof(PatchOrderRequest))
            {
                // At least one of status/items, and neither may be null.
                foreach (var name in new[] { "status", "items" }) schema.Properties[name].Nullable = false;
                schema.AnyOf = new List<OpenApiSchema>
                {
                    new() { Required = new HashSet<string> { "status" } },
                    new() { Required = new HashSet<string> { "items" } }
                };
                ConstrainItems(schema.Properties["items"]);
            }
            else if (context.Type == typeof(OrderLineDto))
            {
                Require(schema, "sku", "quantity", "unitPrice");
                NonBlank(schema.Properties["sku"]);
                schema.Properties["quantity"].Minimum = 1;
                schema.Properties["unitPrice"].Minimum = 0;
                schema.Properties["unitPrice"].Maximum = OrderPayloads.MaxUnitPrice;
            }
        }

        private static void Require(OpenApiSchema schema, params string[] names)
        {
            foreach (var name in names)
            {
                schema.Required.Add(name);
                schema.Properties[name].Nullable = false;
            }
        }

        private static void NonBlank(OpenApiSchema property)
        {
            property.MinLength = 1;
            property.Pattern = @"\S";
        }

        private static void ConstrainItems(OpenApiSchema items)
        {
            items.MinItems = 1;
            items.MaxItems = OrderPayloads.MaxItems;
        }
    }
}
