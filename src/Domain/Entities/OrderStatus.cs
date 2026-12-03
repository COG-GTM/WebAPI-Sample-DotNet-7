namespace Domain.Entities
{
    public enum OrderStatus
    {
        Pending,
        Confirmed,
        Shipped,
        Delivered,
        Cancelled
    }

    public static class OrderStatusExtensions
    {
        private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
        {
            [OrderStatus.Pending] = new[] { OrderStatus.Confirmed, OrderStatus.Cancelled },
            [OrderStatus.Confirmed] = new[] { OrderStatus.Shipped, OrderStatus.Cancelled },
            [OrderStatus.Shipped] = new[] { OrderStatus.Delivered },
            [OrderStatus.Delivered] = Array.Empty<OrderStatus>(),
            [OrderStatus.Cancelled] = Array.Empty<OrderStatus>()
        };

        public static bool CanTransitionTo(this OrderStatus from, OrderStatus to) =>
            AllowedTransitions[from].Contains(to);

        public static string ToWireValue(this OrderStatus status) => status.ToString().ToLowerInvariant();

        public static bool TryParseWireValue(string? value, out OrderStatus status)
        {
            foreach (var candidate in Enum.GetValues<OrderStatus>())
            {
                if (candidate.ToWireValue() == value)
                {
                    status = candidate;
                    return true;
                }
            }
            status = default;
            return false;
        }
    }
}
