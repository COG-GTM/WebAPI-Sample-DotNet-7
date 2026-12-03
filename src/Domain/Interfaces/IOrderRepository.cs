using Domain.Entities;

namespace Domain.Interfaces
{
    public interface IOrderRepository
    {
        Task<(IReadOnlyList<Order> Page, int Total)> List(OrderStatus? status, string? customerId, int offset, int limit);
        Task<Order?> GetById(Guid id);
        Task<Order> Add(Order order);
        Task<bool> Update(Order order);
    }
}
