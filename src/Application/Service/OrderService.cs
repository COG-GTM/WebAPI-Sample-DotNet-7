using Application.Dtos;
using Application.Service.Interfaces;
using Domain.Entities;
using Domain.Interfaces;

namespace Application.Service
{
    public class OrderService : IOrderService
    {
        public const int MaxLimit = 100;
        public const int MaxLines = 500;
        private readonly IOrderRepository _orders;

        public OrderService(IOrderRepository orders)
        {
            _orders = orders;
        }

        public async Task<OrderResult<(IReadOnlyList<OrderDto> Items, int Total)>> List(string? status, int limit, int offset)
        {
            var errors = new List<FieldError>();
            OrderStatus? statusFilter = null;
            if (status is not null)
            {
                if (OrderStatusExtensions.TryParseWireValue(status, out var parsed)) statusFilter = parsed;
                else errors.Add(new FieldError { Field = "status", Message = $"Unknown status '{status}'" });
            }
            if (limit < 1 || limit > MaxLimit) errors.Add(new FieldError { Field = "limit", Message = $"Must be between 1 and {MaxLimit}" });
            if (offset < 0) errors.Add(new FieldError { Field = "offset", Message = "Must be 0 or greater" });
            if (errors.Count > 0)
                return OrderResult<(IReadOnlyList<OrderDto>, int)>.Fail(OrderErrorKind.Validation, "validation_failed", "Invalid query parameters", errors);

            var (items, total) = await _orders.List(statusFilter, limit, offset);
            return OrderResult<(IReadOnlyList<OrderDto>, int)>.Ok((items.Select(ToDto).ToList(), total));
        }

        public async Task<OrderResult<OrderDto>> GetById(Guid id)
        {
            var order = await _orders.GetById(id);
            return order is null ? NotFound(id) : OrderResult<OrderDto>.Ok(ToDto(order));
        }

        public async Task<OrderResult<OrderDto>> Create(CreateOrderRequest request)
        {
            var errors = Validate(request);
            if (errors.Count > 0)
                return OrderResult<OrderDto>.Fail(OrderErrorKind.Validation, "validation_failed", "Order request is invalid", errors);

            var now = DateTime.UtcNow;
            var order = new Order
            {
                Id = Guid.NewGuid(),
                CustomerId = request.CustomerId!.Value,
                Currency = request.Currency!,
                Status = OrderStatus.Pending,
                Lines = request.Lines!.Select(l => new OrderLine { Sku = l.Sku!, Quantity = l.Quantity, UnitPrice = l.UnitPrice!.Value }).ToList(),
                CreatedAt = now,
                UpdatedAt = now
            };
            await _orders.Add(order);
            return OrderResult<OrderDto>.Ok(ToDto(order));
        }

        public async Task<OrderResult<OrderDto>> UpdateStatus(Guid id, PatchOrderRequest request)
        {
            if (!OrderStatusExtensions.TryParseWireValue(request?.Status, out var target))
                return OrderResult<OrderDto>.Fail(OrderErrorKind.Validation, "validation_failed", "Order patch is invalid",
                    new List<FieldError> { new() { Field = "status", Message = $"Unknown status '{request?.Status}'" } });

            var order = await _orders.GetById(id);
            if (order is null) return NotFound(id);

            if (order.Status != target)
            {
                if (!order.Status.CanTransitionTo(target))
                    return OrderResult<OrderDto>.Fail(OrderErrorKind.Conflict, "invalid_status_transition",
                        $"Cannot move order from '{order.Status.ToWireValue()}' to '{target.ToWireValue()}'");

                var current = order.Status;
                order.Status = target;
                order.UpdatedAt = DateTime.UtcNow;
                if (!await _orders.Update(order, current))
                    return OrderResult<OrderDto>.Fail(OrderErrorKind.Conflict, "concurrent_modification",
                        $"Order {id} was changed by another request; reload and retry");
            }
            return OrderResult<OrderDto>.Ok(ToDto(order));
        }

        private static List<FieldError> Validate(CreateOrderRequest request)
        {
            var errors = new List<FieldError>();
            if (request.CustomerId is null || request.CustomerId == Guid.Empty)
                errors.Add(new FieldError { Field = "customer_id", Message = "Required" });
            if (request.Currency is null || request.Currency.Length != 3 || !request.Currency.All(char.IsAsciiLetterUpper))
                errors.Add(new FieldError { Field = "currency", Message = "Must be a 3-letter uppercase currency code, e.g. USD" });
            if (request.Lines is null || request.Lines.Count == 0)
            {
                errors.Add(new FieldError { Field = "lines", Message = "At least one line is required" });
                return errors;
            }
            if (request.Lines.Count > MaxLines)
            {
                errors.Add(new FieldError { Field = "lines", Message = $"At most {MaxLines} lines are allowed" });
                return errors;
            }
            for (var i = 0; i < request.Lines.Count; i++)
            {
                var line = request.Lines[i];
                if (line is null)
                {
                    errors.Add(new FieldError { Field = $"lines[{i}]", Message = "Must not be null" });
                    continue;
                }
                if (string.IsNullOrWhiteSpace(line.Sku)) errors.Add(new FieldError { Field = $"lines[{i}].sku", Message = "Required" });
                if (line.Quantity < 1) errors.Add(new FieldError { Field = $"lines[{i}].quantity", Message = "Must be 1 or greater" });
                if (line.UnitPrice is null) errors.Add(new FieldError { Field = $"lines[{i}].unit_price", Message = "Required" });
                else if (line.UnitPrice < 0) errors.Add(new FieldError { Field = $"lines[{i}].unit_price", Message = "Must be 0 or greater" });
            }
            if (errors.Count == 0)
            {
                try
                {
                    _ = request.Lines.Sum(l => l!.Quantity * l.UnitPrice!.Value);
                }
                catch (OverflowException)
                {
                    errors.Add(new FieldError { Field = "lines", Message = "Order total is out of range" });
                }
            }
            return errors;
        }

        private static OrderResult<OrderDto> NotFound(Guid id) =>
            OrderResult<OrderDto>.Fail(OrderErrorKind.NotFound, "order_not_found", $"Order {id} does not exist");

        private static OrderDto ToDto(Order order) => new()
        {
            Id = order.Id,
            CustomerId = order.CustomerId,
            Status = order.Status.ToWireValue(),
            Currency = order.Currency,
            Lines = order.Lines.Select(l => new OrderLineDto { Sku = l.Sku, Quantity = l.Quantity, UnitPrice = l.UnitPrice }).ToList(),
            TotalAmount = order.TotalAmount,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt
        };
    }
}
