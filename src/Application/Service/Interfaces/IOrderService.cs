using Application.Dtos;

namespace Application.Service.Interfaces
{
    public interface IOrderService
    {
        Task<OrderResult<(IReadOnlyList<OrderDto> Items, int Total)>> List(string? status, int limit, int offset);
        Task<OrderResult<OrderDto>> GetById(Guid id);
        Task<OrderResult<OrderDto>> Create(CreateOrderRequest request);
        Task<OrderResult<OrderDto>> UpdateStatus(Guid id, PatchOrderRequest request);
    }

    public enum OrderErrorKind
    {
        Validation,
        NotFound,
        Conflict
    }

    public sealed class OrderResult<T>
    {
        public T? Value { get; private init; }
        public OrderErrorKind? ErrorKind { get; private init; }
        public ErrorBody? Error { get; private init; }
        public bool IsSuccess => ErrorKind is null;

        public static OrderResult<T> Ok(T value) => new() { Value = value };

        public static OrderResult<T> Fail(OrderErrorKind kind, string code, string message, List<FieldError>? details = null) =>
            new() { ErrorKind = kind, Error = new ErrorBody { Code = code, Message = message, Details = details } };
    }
}
