using Domain.Entities;

namespace Application.Dtos
{
    public record OrderLineDto(string Sku, int Quantity, decimal UnitPrice);

    public record OrderDto(
        Guid Id,
        string CustomerId,
        OrderStatus Status,
        string Currency,
        IReadOnlyList<OrderLineDto> Items,
        decimal Total,
        DateTime CreatedAt,
        DateTime UpdatedAt);

    public record CreateOrderRequest(string CustomerId, string Currency, IReadOnlyList<OrderLineDto> Items);

    public record PatchOrderRequest(OrderStatus? Status, IReadOnlyList<OrderLineDto>? Items);

    public record OrderPage(IReadOnlyList<OrderDto> Orders, int Total);

    public enum OrderUpdateOutcome
    {
        Updated,
        NotFound,
        Conflict
    }

    public record OrderUpdateResult(OrderUpdateOutcome Outcome, OrderDto? Order = null, string? Error = null);
}
