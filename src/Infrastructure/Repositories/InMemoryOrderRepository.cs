using System.Collections.Concurrent;
using Domain.Entities;
using Domain.Interfaces;

namespace Infrastructure.Repositories
{
    /// <summary>
    /// Interim process-local order store until the EF Core orders model lands (SCN-20).
    /// Returns copies so callers cannot mutate stored state without calling Update.
    /// </summary>
    public class InMemoryOrderRepository : IOrderRepository
    {
        private readonly ConcurrentDictionary<Guid, Order> _orders = new();
        private readonly ConcurrentDictionary<Guid, long> _insertionOrder = new();
        private long _nextSequence;

        public Task<(IReadOnlyList<Order> Page, int Total)> List(OrderStatus? status, string? customerId, int offset, int limit)
        {
            var matching = _orders.Values
                .Where(o => status is null || o.Status == status)
                .Where(o => customerId is null || o.CustomerId == customerId)
                .OrderBy(o => o.CreatedAt)
                .ThenBy(o => _insertionOrder.GetValueOrDefault(o.Id))
                .ToList();

            IReadOnlyList<Order> page = matching.Skip(offset).Take(limit).Select(Copy).ToList();
            return Task.FromResult((page, matching.Count));
        }

        public Task<Order?> GetById(Guid id) =>
            Task.FromResult(_orders.TryGetValue(id, out var order) ? Copy(order) : null);

        public Task<Order> Add(Order order)
        {
            _insertionOrder.TryAdd(order.Id, Interlocked.Increment(ref _nextSequence));
            if (!_orders.TryAdd(order.Id, Copy(order)))
                throw new InvalidOperationException($"Order {order.Id} already exists");
            return Task.FromResult(Copy(order));
        }

        public Task<bool> Update(Order order)
        {
            if (!_orders.TryGetValue(order.Id, out var stored) || stored.Version != order.Version)
                return Task.FromResult(false);

            var updated = Copy(order);
            updated.Version = order.Version + 1;
            var replaced = _orders.TryUpdate(order.Id, updated, stored);
            if (replaced) order.Version = updated.Version;
            return Task.FromResult(replaced);
        }

        public void Clear()
        {
            _orders.Clear();
            _insertionOrder.Clear();
        }

        private static Order Copy(Order o) => new()
        {
            Id = o.Id,
            CustomerId = o.CustomerId,
            Status = o.Status,
            Currency = o.Currency,
            CreatedAt = o.CreatedAt,
            UpdatedAt = o.UpdatedAt,
            Version = o.Version,
            Items = o.Items.Select(i => new OrderLine { Sku = i.Sku, Quantity = i.Quantity, UnitPrice = i.UnitPrice }).ToList()
        };
    }
}
