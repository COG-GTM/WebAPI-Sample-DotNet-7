using Application.Dtos;
using Application.Service;
using Domain.Entities;
using Domain.Interfaces;
using FakeItEasy;

namespace Application.Tests
{
    public class OrderServiceTests
    {
        private static readonly DateTime Now = new(2026, 12, 3, 11, 0, 0, DateTimeKind.Utc);

        private readonly IOrderRepository repository = A.Fake<IOrderRepository>();
        private readonly OrderService service;

        public OrderServiceTests()
        {
            A.CallTo(() => repository.Add(A<Order>._)).ReturnsLazily((Order o) => o);
            A.CallTo(() => repository.Update(A<Order>._)).Returns(true);
            service = new OrderService(repository, () => Now);
        }

        private Order Existing(OrderStatus status)
        {
            var order = new Order
            {
                Id = Guid.NewGuid(),
                CustomerId = "cust-1",
                Currency = "USD",
                Status = status,
                Items = new() { new OrderLine { Sku = "SKU-1", Quantity = 2, UnitPrice = 10m } },
                CreatedAt = Now.AddDays(-1),
                UpdatedAt = Now.AddDays(-1)
            };
            A.CallTo(() => repository.GetById(order.Id)).Returns(order);
            return order;
        }

        [Fact]
        public async Task Create_Assigns_Id_Pending_Status_Timestamps_And_Total()
        {
            var result = await service.Create(new CreateOrderRequest("cust-1", "EUR",
                new[] { new OrderLineDto("SKU-1", 2, 19.99m), new OrderLineDto("SKU-2", 1, 5.50m) }));

            Assert.NotEqual(Guid.Empty, result.Id);
            Assert.Equal(OrderStatus.Pending, result.Status);
            Assert.Equal(45.48m, result.Total);
            Assert.Equal(Now, result.CreatedAt);
            Assert.Equal(Now, result.UpdatedAt);
            A.CallTo(() => repository.Add(A<Order>.That.Matches(o => o.CustomerId == "cust-1" && o.Items.Count == 2))).MustHaveHappenedOnceExactly();
        }

        [Fact]
        public async Task GetById_Unknown_Returns_Null()
        {
            A.CallTo(() => repository.GetById(A<Guid>._)).Returns((Order?)null);
            Assert.Null(await service.GetById(Guid.NewGuid()));
        }

        [Fact]
        public async Task List_Maps_Page_And_Total()
        {
            var order = Existing(OrderStatus.Pending);
            A.CallTo(() => repository.List(OrderStatus.Pending, "cust-1", 0, 20))
                .Returns(((IReadOnlyList<Order>)new[] { order }, 7));

            var page = await service.List(OrderStatus.Pending, "cust-1", 0, 20);

            Assert.Equal(7, page.Total);
            Assert.Equal(order.Id, Assert.Single(page.Orders).Id);
        }

        [Theory]
        [InlineData(OrderStatus.Pending, OrderStatus.Confirmed)]
        [InlineData(OrderStatus.Pending, OrderStatus.Cancelled)]
        [InlineData(OrderStatus.Confirmed, OrderStatus.Shipped)]
        [InlineData(OrderStatus.Confirmed, OrderStatus.Cancelled)]
        [InlineData(OrderStatus.Shipped, OrderStatus.Delivered)]
        [InlineData(OrderStatus.Shipped, OrderStatus.Shipped)]
        public async Task Patch_Allowed_Transition_Updates(OrderStatus from, OrderStatus to)
        {
            var order = Existing(from);

            var result = await service.Patch(order.Id, new PatchOrderRequest(to, null));

            Assert.Equal(OrderUpdateOutcome.Updated, result.Outcome);
            Assert.Equal(to, result.Order!.Status);
            Assert.Equal(Now, result.Order.UpdatedAt);
        }

        [Theory]
        [InlineData(OrderStatus.Pending, OrderStatus.Shipped)]
        [InlineData(OrderStatus.Shipped, OrderStatus.Cancelled)]
        [InlineData(OrderStatus.Delivered, OrderStatus.Pending)]
        [InlineData(OrderStatus.Cancelled, OrderStatus.Confirmed)]
        public async Task Patch_Disallowed_Transition_Is_Conflict(OrderStatus from, OrderStatus to)
        {
            var order = Existing(from);

            var result = await service.Patch(order.Id, new PatchOrderRequest(to, null));

            Assert.Equal(OrderUpdateOutcome.Conflict, result.Outcome);
            Assert.Equal($"Cannot transition order from {from.ToString().ToLowerInvariant()} to {to.ToString().ToLowerInvariant()}", result.Error);
            A.CallTo(() => repository.Update(A<Order>._)).MustNotHaveHappened();
        }

        [Fact]
        public async Task Patch_Items_On_Pending_Order_Replaces_Lines()
        {
            var order = Existing(OrderStatus.Pending);

            var result = await service.Patch(order.Id, new PatchOrderRequest(null, new[] { new OrderLineDto("SKU-9", 3, 2.5m) }));

            Assert.Equal(OrderUpdateOutcome.Updated, result.Outcome);
            Assert.Equal("SKU-9", Assert.Single(result.Order!.Items).Sku);
            Assert.Equal(7.5m, result.Order.Total);
        }

        [Fact]
        public async Task Patch_Items_On_Confirmed_Order_Is_Conflict()
        {
            var order = Existing(OrderStatus.Confirmed);

            var result = await service.Patch(order.Id, new PatchOrderRequest(null, new[] { new OrderLineDto("SKU-9", 1, 1m) }));

            Assert.Equal(OrderUpdateOutcome.Conflict, result.Outcome);
            Assert.Contains("pending", result.Error);
        }

        [Fact]
        public async Task Patch_Lost_Optimistic_Update_Is_Conflict()
        {
            var order = Existing(OrderStatus.Pending);
            A.CallTo(() => repository.Update(A<Order>._)).Returns(false);

            var result = await service.Patch(order.Id, new PatchOrderRequest(OrderStatus.Confirmed, null));

            Assert.Equal(OrderUpdateOutcome.Conflict, result.Outcome);
            Assert.Equal("Order was modified by another request, retry the update", result.Error);
        }

        [Fact]
        public async Task Patch_Unknown_Order_Is_NotFound()
        {
            A.CallTo(() => repository.GetById(A<Guid>._)).Returns((Order?)null);

            var result = await service.Patch(Guid.NewGuid(), new PatchOrderRequest(OrderStatus.Confirmed, null));

            Assert.Equal(OrderUpdateOutcome.NotFound, result.Outcome);
        }
    }
}
