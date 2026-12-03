using Domain.Common;

namespace Domain.Entities
{
    public class Order : EntityBase
    {
        public Guid CustomerId { get; set; }
        public OrderStatus Status { get; set; } = OrderStatus.Pending;
        public string Currency { get; set; } = "USD";
        public List<OrderLine> Lines { get; set; } = new();
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public decimal TotalAmount =>
            Math.Round(Lines.Sum(l => l.Quantity * l.UnitPrice), 2, MidpointRounding.ToEven);
    }

    public class OrderLine
    {
        public string Sku { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
    }
}
