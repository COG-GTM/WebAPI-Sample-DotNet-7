using Domain.Entities;
using Domain.Interfaces;

namespace Infrastructure.Repositories
{
    // Interim store until the EF Core model lands (SCN-20); registered as a singleton.
    public sealed class InMemoryOrderRepository : IOrderRepository
    {
        private readonly object _gate = new();
        private readonly Dictionary<Guid, Order> _orders = new();

        public InMemoryOrderRepository(IEnumerable<Order>? seed = null)
        {
            foreach (var order in seed ?? Enumerable.Empty<Order>()) _orders[order.Id] = Clone(order);
        }

        public Task<(IReadOnlyList<Order> Items, int Total)> List(OrderStatus? status, int limit, int offset)
        {
            lock (_gate)
            {
                var query = _orders.Values.Where(o => status is null || o.Status == status)
                    .OrderBy(o => o.CreatedAt).ThenBy(o => o.Id).ToList();
                IReadOnlyList<Order> page = query.Skip(offset).Take(limit).Select(Clone).ToList();
                return Task.FromResult((page, query.Count));
            }
        }

        public Task<Order?> GetById(Guid id)
        {
            lock (_gate) return Task.FromResult(_orders.TryGetValue(id, out var o) ? Clone(o) : null);
        }

        public Task<Order> Add(Order order)
        {
            lock (_gate) _orders[order.Id] = Clone(order);
            return Task.FromResult(order);
        }

        public Task<bool> Update(Order order, OrderStatus expectedStatus)
        {
            lock (_gate)
            {
                if (!_orders.TryGetValue(order.Id, out var stored) || stored.Status != expectedStatus) return Task.FromResult(false);
                _orders[order.Id] = Clone(order);
                return Task.FromResult(true);
            }
        }

        private static Order Clone(Order o) => new()
        {
            Id = o.Id,
            CustomerId = o.CustomerId,
            Status = o.Status,
            Currency = o.Currency,
            CreatedAt = o.CreatedAt,
            UpdatedAt = o.UpdatedAt,
            Lines = o.Lines.Select(l => new OrderLine { Sku = l.Sku, Quantity = l.Quantity, UnitPrice = l.UnitPrice }).ToList()
        };

        public static IEnumerable<Order> SampleOrders()
        {
            var t = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);
            yield return new Order
            {
                Id = Guid.Parse("3f2b8c1e-0a4d-4c6e-9b7a-1d2e3f4a5b60"), CustomerId = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"),
                Status = OrderStatus.Pending, Currency = "USD", CreatedAt = t, UpdatedAt = t,
                Lines = new() { new() { Sku = "SKU-1001", Quantity = 2, UnitPrice = 19.99m }, new() { Sku = "SKU-2002", Quantity = 1, UnitPrice = 5.50m } }
            };
            yield return new Order
            {
                Id = Guid.Parse("7c9d0e1f-2a3b-4c5d-8e6f-708192a3b4c5"), CustomerId = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000002"),
                Status = OrderStatus.Shipped, Currency = "EUR", CreatedAt = t.AddHours(2), UpdatedAt = t.AddDays(1),
                Lines = new() { new() { Sku = "SKU-3003", Quantity = 3, UnitPrice = 12.00m } }
            };
            yield return new Order
            {
                Id = Guid.Parse("b5e6f708-1920-4a3b-9c4d-5e6f7a8b9c0d"), CustomerId = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"),
                Status = OrderStatus.Delivered, Currency = "GBP", CreatedAt = t.AddHours(5), UpdatedAt = t.AddDays(3),
                Lines = new() { new() { Sku = "SKU-4004", Quantity = 1, UnitPrice = 249.00m } }
            };
        }
    }
}
