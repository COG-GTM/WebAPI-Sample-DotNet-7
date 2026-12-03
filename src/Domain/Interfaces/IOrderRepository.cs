using Domain.Entities;

namespace Domain.Interfaces
{
    public interface IOrderRepository
    {
        Task<(IReadOnlyList<Order> Page, int Total)> List(OrderStatus? status, string? customerId, int offset, int limit);
        Task<Order?> GetById(Guid id);
        Task<Order> Add(Order order);
        /// <summary>Optimistic update: succeeds only if the stored order still has <paramref name="order"/>'s Version, which is then incremented.</summary>
        Task<bool> Update(Order order);
    }
}
