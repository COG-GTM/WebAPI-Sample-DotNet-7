using Application.Dtos;
using Domain.Entities;

namespace Application.Service.Interfaces
{
    public interface IOrderService
    {
        Task<OrderPage> List(OrderStatus? status, string? customerId, int offset, int limit);
        Task<OrderDto?> GetById(Guid id);
        Task<OrderDto> Create(CreateOrderRequest request);
        Task<OrderUpdateResult> Patch(Guid id, PatchOrderRequest request);
    }
}
