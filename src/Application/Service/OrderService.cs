using Application.Dtos;
using Application.Service.Interfaces;
using Domain.Entities;
using Domain.Interfaces;

namespace Application.Service
{
    public class OrderService : IOrderService
    {
        private readonly IOrderRepository _orders;
        private readonly Func<DateTime> _utcNow;

        public OrderService(IOrderRepository orders) : this(orders, () => DateTime.UtcNow) { }

        public OrderService(IOrderRepository orders, Func<DateTime> utcNow)
        {
            _orders = orders;
            _utcNow = utcNow;
        }

        public async Task<OrderPage> List(OrderStatus? status, string? customerId, int offset, int limit)
        {
            var (page, total) = await _orders.List(status, customerId, offset, limit);
            return new OrderPage(page.Select(ToDto).ToList(), total);
        }

        public async Task<OrderDto?> GetById(Guid id)
        {
            var order = await _orders.GetById(id);
            return order is null ? null : ToDto(order);
        }

        public async Task<OrderDto> Create(CreateOrderRequest request)
        {
            var now = _utcNow();
            var order = new Order
            {
                Id = Guid.NewGuid(),
                CustomerId = request.CustomerId,
                Currency = request.Currency,
                Status = OrderStatus.Pending,
                Items = ToLines(request.Items),
                CreatedAt = now,
                UpdatedAt = now
            };
            return ToDto(await _orders.Add(order));
        }

        public async Task<OrderUpdateResult> Patch(Guid id, PatchOrderRequest request)
        {
            var order = await _orders.GetById(id);
            if (order is null) return new OrderUpdateResult(OrderUpdateOutcome.NotFound);

            if (request.Items is not null)
            {
                if (order.Status != OrderStatus.Pending)
                    return Conflict($"Items can only be changed while the order is pending (current status: {Name(order.Status)})");
                order.Items = ToLines(request.Items);
            }

            if (request.Status is { } next)
            {
                if (!order.CanTransitionTo(next))
                    return Conflict($"Cannot transition order from {Name(order.Status)} to {Name(next)}");
                order.Status = next;
            }

            order.UpdatedAt = _utcNow();
            if (!await _orders.Update(order))
            {
                return await _orders.GetById(id) is null
                    ? new OrderUpdateResult(OrderUpdateOutcome.NotFound)
                    : Conflict("Order was modified by another request, retry the update");
            }
            return new OrderUpdateResult(OrderUpdateOutcome.Updated, ToDto(order));
        }

        private static OrderUpdateResult Conflict(string message) => new(OrderUpdateOutcome.Conflict, Error: message);

        private static string Name(OrderStatus status) => status.ToString().ToLowerInvariant();

        private static List<OrderLine> ToLines(IEnumerable<OrderLineDto> items) =>
            items.Select(i => new OrderLine { Sku = i.Sku, Quantity = i.Quantity, UnitPrice = i.UnitPrice }).ToList();

        private static OrderDto ToDto(Order o) => new(
            o.Id,
            o.CustomerId,
            o.Status,
            o.Currency,
            o.Items.Select(i => new OrderLineDto(i.Sku, i.Quantity, i.UnitPrice)).ToList(),
            o.Total,
            o.CreatedAt,
            o.UpdatedAt);
    }
}
