using System.Text.Json.Serialization;

namespace Application.Dtos
{
    public class OrderDto
    {
        [JsonPropertyName("id")] public Guid Id { get; set; }
        [JsonPropertyName("customer_id")] public Guid CustomerId { get; set; }
        [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
        [JsonPropertyName("currency")] public string Currency { get; set; } = string.Empty;
        [JsonPropertyName("lines")] public List<OrderLineDto> Lines { get; set; } = new();
        [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
        [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
        [JsonPropertyName("updated_at")] public DateTime UpdatedAt { get; set; }
    }

    public class OrderLineDto
    {
        [JsonPropertyName("sku")] public string? Sku { get; set; }
        [JsonPropertyName("quantity")] public int Quantity { get; set; }
        [JsonPropertyName("unit_price")] public decimal? UnitPrice { get; set; }
    }

    public class CreateOrderRequest
    {
        [JsonPropertyName("customer_id")] public Guid? CustomerId { get; set; }
        [JsonPropertyName("currency")] public string? Currency { get; set; }
        [JsonPropertyName("lines")] public List<OrderLineDto>? Lines { get; set; }
    }

    public class PatchOrderRequest
    {
        [JsonPropertyName("status")] public string? Status { get; set; }
    }

    public class ErrorResponse
    {
        [JsonPropertyName("error")] public ErrorBody Error { get; set; } = new();
    }

    public class ErrorBody
    {
        [JsonPropertyName("code")] public string Code { get; set; } = string.Empty;
        [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;

        [JsonPropertyName("details")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<FieldError>? Details { get; set; }
    }

    public class FieldError
    {
        [JsonPropertyName("field")] public string Field { get; set; } = string.Empty;
        [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    }
}
