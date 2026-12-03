using Domain.Entities;

namespace Domain.Interfaces
{
    public interface IOrderRepository
    {
        Task<(IReadOnlyList<Order> Items, int Total)> List(OrderStatus? status, int limit, int offset);
        Task<Order?> GetById(Guid id);
        Task<Order> Add(Order order);
        // Saves the order only if its stored status still equals expectedStatus; returns false otherwise.
        Task<bool> Update(Order order, OrderStatus expectedStatus);
    }
}
